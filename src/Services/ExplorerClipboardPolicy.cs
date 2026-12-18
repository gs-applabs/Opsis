using System;
using System.Buffers.Binary;

namespace MotionDesk.Services;

internal enum ExplorerClipboardIntent { Copy, Move, Unsupported }

// Preferred DropEffect is advisory, never permission to mutate a source.
// Missing effect is copy. Conflicting/unknown flags cannot become a move.
internal static class ExplorerClipboardPolicy
{
    internal static ExplorerClipboardIntent Parse(byte[]? effect)
    {
        if(effect==null)return ExplorerClipboardIntent.Copy;
        if(effect.Length!=4)return ExplorerClipboardIntent.Unsupported;
        return BinaryPrimitives.ReadUInt32LittleEndian(effect) switch
        {
            1 or 5=>ExplorerClipboardIntent.Copy,
            2=>ExplorerClipboardIntent.Move,
            _=>ExplorerClipboardIntent.Unsupported
        };
    }
    internal static byte[] Encode(bool move)=>new byte[]{move?(byte)2:(byte)1,0,0,0};
    internal static bool SameVolume(string? sourceRoot,string? destinationRoot)=>
        !string.IsNullOrEmpty(sourceRoot)&&!string.IsNullOrEmpty(destinationRoot)&&
        string.Equals(sourceRoot,destinationRoot,StringComparison.OrdinalIgnoreCase);
}
