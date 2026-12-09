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
        NativeReferenceEvidence? nativeReference = null;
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
            if (target == null)
            {
                // A separate native reference is diagnostic only. It can never satisfy
                // the Media Suite acceptance gate or be selected as its provider.
                nativeReference = await ObserveNativeReferenceAsync(manager, marker, folder, token);
                throw new InvalidOperationException("Actual Media Suite fixture session not published; native reference: " + nativeReference.Status);
            }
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
                observedSources = observations, marker, failure, nativeReference,
                scope = "real Electron provider + production SMTC selection/reader + play/pause readback while both pinned plugins and calendar widget are loaded"
            }));
        }
    }
    private sealed record NativeReferenceEvidence(string Status, string? Source, string? Error);

    private static async Task<NativeReferenceEvidence> ObserveNativeReferenceAsync(
        GlobalSystemMediaTransportControlsSessionManager manager, string marker, string folder, CancellationToken token)
    {
        // Only a short local generated fixture on the existing disposable CI runner.
        // No endpoint, registry or system service changes; not a production player.
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(token);
        budget.CancelAfter(TimeSpan.FromSeconds(9));
        string title = marker + "-NATIVE-REFERENCE";
        string wav = Path.Combine(folder, "native-reference.wav");
        try
        {
            using (var writer = new BinaryWriter(File.Create(wav)))
            {
                const int rate = 16000, samples = rate * 12, bytes = samples * 2;
                writer.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
                writer.Write(bytes + 36);
                writer.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
                writer.Write(16); writer.Write((short)1); writer.Write((short)1);
                writer.Write(rate); writer.Write(rate * 2); writer.Write((short)2); writer.Write((short)16);
                writer.Write(System.Text.Encoding.ASCII.GetBytes("data")); writer.Write(bytes);
                for (int i = 0; i < samples; i++)
                    writer.Write((short)(100 * Math.Sin(2 * Math.PI * 440 * i / rate)));
            }
            using var player = new Windows.Media.Playback.MediaPlayer();
            using var source = Windows.Media.Core.MediaSource.CreateFromUri(new Uri(wav));
            var item = new Windows.Media.Playback.MediaPlaybackItem(source);
            var props = item.GetDisplayProperties();
            props.Type = Windows.Media.MediaPlaybackType.Music;
            props.MusicProperties.Title = title;
            item.ApplyDisplayProperties(props);
            player.Volume = 0.05;
            player.Source = item;
            player.Play();
            for (int i = 0; i < 16; i++)
            {
                budget.Token.ThrowIfCancellationRequested();
                foreach (var session in manager.GetSessions())
                {
                    var metadata = await session.TryGetMediaPropertiesAsync().AsTask(budget.Token);
                    if (metadata.Title == title)
                        return new("visible", session.SourceAppUserModelId, null);
                }
                await Task.Delay(350, budget.Token);
            }
            return new("not-visible", null, null);
        }
        catch (Exception ex) { return new("unavailable", null, ex.GetType().Name + ": " + ex.Message); }
        finally { try { File.Delete(wav); } catch { } }
    }

}
