namespace MotionDesk.Services;

// Shared verified apply/rollback for current-user shell preferences. No registry ownership or polling.
internal static class ShellPreferenceTransaction
{
    internal static void Apply(
        IReadOnlyDictionary<string, int?> before, IReadOnlyDictionary<string, int?> changes,
        Func<string, int?> read, Action<string, int?> write, Action checkWritable)
    {
        var attempted = new List<string>();
        try
        {
            foreach (var pair in changes)
            {
                if (before[pair.Key] == pair.Value) continue;
                checkWritable();
                if (read(pair.Key) != before[pair.Key])
                    throw new InvalidOperationException("Shell preference changed outside Opsis: " + pair.Key);
                attempted.Add(pair.Key);
                write(pair.Key, pair.Value);
                if (read(pair.Key) != pair.Value)
                    throw new IOException("Shell preference could not be verified: " + pair.Key);
            }
        }
        catch (Exception failure)
        {
            var errors = new List<Exception> { failure };
            foreach (var id in attempted.AsEnumerable().Reverse())
            {
                try
                {
                    var current = read(id);
                    if (current == before[id]) continue;
                    if (current != changes[id])
                        throw new InvalidOperationException("Shell rollback refused external change: " + id);
                    write(id, before[id]);
                    if (read(id) != before[id]) throw new IOException("Shell rollback verification failed: " + id);
                }
                catch (Exception ex) { errors.Add(ex); }
            }
            if (errors.Count > 1)
                throw new AggregateException("Shell update and rollback failed; original backup retained.", errors);
            throw;
        }
    }

}
