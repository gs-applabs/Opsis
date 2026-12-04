namespace MotionDesk.Services;

// Shared verified apply/rollback for current-user shell preferences. No registry ownership or polling.
internal static class ShellPreferenceTransaction
{
    internal static void Apply<T>(
        IReadOnlyDictionary<string, T> before, IReadOnlyDictionary<string, T> changes,
        Func<string, T> read, Action<string, T> write, Action checkWritable)
    {
        var equals = EqualityComparer<T>.Default;
        // Validate the full plan before changing any registry value.
        if (changes.Keys.Any(id => !before.ContainsKey(id))) throw new ArgumentException("Missing original shell preference.");
        var attempted = new List<string>();
        try
        {
            foreach (var pair in changes)
            {
                if (equals.Equals(before[pair.Key], pair.Value)) continue;
                checkWritable();
                if (!equals.Equals(read(pair.Key), before[pair.Key]))
                    throw new InvalidOperationException("Shell preference changed outside Opsis: " + pair.Key);
                attempted.Add(pair.Key);
                write(pair.Key, pair.Value);
                if (!equals.Equals(read(pair.Key), pair.Value))
                    throw new IOException("Shell preference could not be verified: " + pair.Key);
            }
            // A later native write may have changed an earlier preference.
            // Detect this before reporting success; rollback preserves external edits.
            foreach (var id in attempted)
                if (!equals.Equals(read(id), changes[id]))
                    throw new IOException("Shell final readback changed: " + id);
        }
        catch (Exception failure)
        {
            var errors = new List<Exception> { failure };
            foreach (var id in attempted.AsEnumerable().Reverse())
            {
                try
                {
                    var current = read(id);
                    if (equals.Equals(current, before[id])) continue;
                    if (!equals.Equals(current, changes[id]))
                        throw new InvalidOperationException("Shell rollback refused external change: " + id);
                    write(id, before[id]);
                    if (!equals.Equals(read(id), before[id])) throw new IOException("Shell rollback verification failed: " + id);
                }
                catch (Exception ex) { errors.Add(ex); }
            }
            if (errors.Count > 1)
                throw new AggregateException("Shell update and rollback failed; original backup retained.", errors);
            throw;
        }
    }

}
