namespace MotionDesk.Services;

// Caller holds the capture owner's existing lock. No independent capture, timer, file or transport.
internal sealed class StereoSampleRing
{
    private readonly byte[] left = new byte[SharedLoopbackCapture.RingLength];
    private readonly byte[] right = new byte[SharedLoopbackCapture.RingLength];
    private int position, count, channels;

    internal void Reset()
    {
        Array.Fill(left, (byte)128);
        Array.Fill(right, (byte)128);
        position = count = channels = 0;
    }

    internal void SetChannels(int value)
    {
        if (channels == value) return;
        Reset();
        channels = value;
    }

    private static byte Quantize(float value) =>
        (byte)Math.Clamp(Math.Round(128 * (1 + (float.IsFinite(value) ? Math.Clamp(value, -1f, 1f) : 0f))), 0, 255);

    internal void Append(float l, float r)
    {
        if (channels != 2) return;
        left[position] = Quantize(l);
        right[position] = Quantize(r);
        position = (position + 1) % left.Length;
        count = Math.Min(count + 1, left.Length);
    }

    internal static void Clear(byte[] l, byte[] r)
    {
        Array.Fill(l, (byte)128);
        Array.Fill(r, (byte)128);
    }

    internal bool CopyLatest(byte[] l, byte[] r)
    {
        if (l.Length == 0 || l.Length != r.Length || l.Length > left.Length || ReferenceEquals(l, r))
            throw new ArgumentException("Unexpected stereo visualizer buffers.");
        if (channels != 2 || count < left.Length)
        {
            Clear(l, r);
            return false;
        }
        for (int i = 0; i < l.Length; i++)
        {
            int index = (position + i * left.Length / l.Length) % left.Length;
            l[i] = left[index];
            r[i] = right[index];
        }
        return true;
    }
}
