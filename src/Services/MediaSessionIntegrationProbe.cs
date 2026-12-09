using System.Text.Json;
using Windows.Media.Control;

namespace MotionDesk.Services;

// CI diagnostic only: exercises the existing SMTC provider and production
// reader in the same process as the actual Crawler and calendar plugins.
internal static class MediaSessionIntegrationProbe
{
    internal static async Task VerifyAsync(string marker, string folder, CancellationToken token)
    {
        if (!marker.StartsWith("OPSIS-SMTC-", StringComparison.Ordinal) || marker.Length > 80)
            throw new InvalidDataException("Invalid isolated media fixture marker.");
        var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask(token);
        var observations = new List<string>();
        var report = Path.Combine(folder, "live-media-session.json");
        GlobalSystemMediaTransportControlsSession? target = null;
        bool passed = false;
        string? failure = null;
        try
        {
            for (int i = 0; i < 80 && target == null; i++)
            {
                token.ThrowIfCancellationRequested();
                foreach (var candidate in manager.GetSessions())
                {
                    var props = await candidate.TryGetMediaPropertiesAsync().AsTask(token);
                    string source = candidate.SourceAppUserModelId;
                    if (!observations.Contains(source, StringComparer.Ordinal)) observations.Add(source);
                    if (props.Title == marker || props.Title == marker + ".wav")
                    { target = candidate; break; }
                }
                if (target == null) await Task.Delay(350, token);
            }
            if (target == null) throw new InvalidOperationException("Actual Media Suite fixture session not published.");
            string actualSource = target.SourceAppUserModelId;
            if (!MediaSuiteDetector.IsSessionSource(actualSource))
                throw new InvalidOperationException("Actual Media Suite source identity differs from declared contract: " + actualSource);
            var preferred = MediaSuiteDetector.PreferredSession(manager.GetCurrentSession(), manager.GetSessions(), s => s.SourceAppUserModelId);
            if (preferred == null || preferred.SourceAppUserModelId != actualSource)
                throw new InvalidOperationException("Production source selection did not choose Media Suite.");
            async Task WaitState(GlobalSystemMediaTransportControlsSessionPlaybackStatus expected)
            {
                for (int i = 0; i < 40; i++)
                {
                    token.ThrowIfCancellationRequested();
                    if (target.GetPlaybackInfo().PlaybackStatus == expected) return;
                    await Task.Delay(200, token);
                }
                throw new InvalidOperationException("Media transport readback did not reach " + expected);
            }
            await WaitState(GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing);
            using (var reader = new OpsisMusicOverlay.MediaSessionReader())
            {
                var snapshot = await reader.ReadAsync(token);
                if (snapshot == null || snapshot.Track.Source != actualSource ||
                    (snapshot.Track.Title != marker && snapshot.Track.Title != marker + ".wav"))
                    throw new InvalidOperationException("Production overlay reader did not observe the actual fixture.");
            }
            if (!target.GetPlaybackInfo().Controls.IsPauseEnabled || !await target.TryPauseAsync().AsTask(token))
                throw new InvalidOperationException("Actual Media Suite refused pause.");
            await WaitState(GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused);
            if (!target.GetPlaybackInfo().Controls.IsPlayEnabled || !await target.TryPlayAsync().AsTask(token))
                throw new InvalidOperationException("Actual Media Suite refused play.");
            await WaitState(GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing);
            passed = true;
        }
        catch (Exception ex) { failure = ex.ToString(); throw; }
        finally
        {
            File.WriteAllText(report, JsonSerializer.Serialize(new
            {
                schema = 1, passed, source = target?.SourceAppUserModelId,
                observedSources = observations, marker, failure,
                scope = "real Electron provider + production SMTC selection/reader + play/pause readback while both pinned plugins and calendar widget are loaded"
            }));
        }
    }
}
