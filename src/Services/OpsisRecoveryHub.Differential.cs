using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;

namespace MotionDesk.Services;

public static partial class OpsisRecoveryHub
{
    // Bounded differential against one exact full encrypted archive, not an
    // unbounded incremental chain. Full v1 format and its reader are unchanged.
    internal const string DifferentialBackupExtension=".opsisdelta";
    private static readonly byte[] DifferentialMagic="OPSISDIF1"u8.ToArray();
    private const int BaseDigestLength=32,DifferentialMaxPlain=PortableMaxPlain+BaseDigestLength,
        DifferentialMaxArchive=PortableHeader+DifferentialMaxPlain+PortableTag;
    internal sealed record DifferentialBackupResult(int ChangedFiles,int ReusedFiles,int OmittedBaseFiles,long Bytes);

    private static Dictionary<string,(FileEntry Entry,int Offset,int Length)> IndexFull(
        SnapshotManifest manifest,List<(int Offset,int Length)> parts)
    {
        var index=new Dictionary<string,(FileEntry,int,int)>(StringComparer.OrdinalIgnoreCase);
        for(int n=0;n<manifest.Files.Count;n++)
            index.Add(manifest.Files[n].RelativePath,(manifest.Files[n],parts[n].Offset,parts[n].Length));
        return index;
    }

    internal static DifferentialBackupResult ExportDifferentialSnapshot(string id,string baseArchive,
        string destination,string password)
    {
        RequirePassword(password);
        baseArchive=PortablePath(baseArchive);
        destination=PortablePath(destination,DifferentialBackupExtension);
        if(File.Exists(destination)||Directory.Exists(destination))throw new IOException("Choose a new differential backup file.");
        byte[]? basePlain=null,plain=null;
        List<(byte[] bytes,string dest,string relative)>? verified=null;
        try
        {
            var baseBytes=ReadPortableArchive(baseArchive);
            basePlain=DecryptPortablePayload(baseBytes,password);
            var (baseManifest,baseParts)=ParsePortablePayload(basePlain);
            var index=IndexFull(baseManifest,baseParts);
            int changed=0,reused=0,omitted;
            lock(Sync)
            {
                var target=ReadSnapshotManifest(id);
                verified=ReadVerifiedRestore(target);
                var manifestBytes=JsonSerializer.SerializeToUtf8Bytes(target);
                if(manifestBytes.Length>PortableManifestLimit)throw new InvalidDataException("Differential manifest quota exceeded.");
                var reuse=new bool[target.Files.Count];
                int length=BaseDigestLength+4+manifestBytes.Length+4*target.Files.Count;
                for(int n=0;n<target.Files.Count;n++)
                {
                    var entry=target.Files[n];
                    reuse[n]=index.TryGetValue(entry.RelativePath,out var previous)&&
                        previous.Entry.Sha256.Equals(entry.Sha256,StringComparison.OrdinalIgnoreCase)&&
                        previous.Length==verified[n].bytes.Length;
                    if(reuse[n])reused++;else{changed++;length+=verified[n].bytes.Length;}
                }
                if(length>DifferentialMaxPlain)throw new InvalidDataException("Differential payload quota exceeded.");
                var targetPaths=target.Files.Select(x=>x.RelativePath).ToHashSet(StringComparer.OrdinalIgnoreCase);
                omitted=baseManifest.Files.Count(x=>!targetPaths.Contains(x.RelativePath));
                plain=new byte[length];
                SHA256.HashData(baseBytes).CopyTo(plain,0);
                int offset=BaseDigestLength;
                void WriteLength(int count){BinaryPrimitives.WriteInt32LittleEndian(plain.AsSpan(offset,4),count);offset+=4;}
                WriteLength(manifestBytes.Length);manifestBytes.CopyTo(plain,offset);offset+=manifestBytes.Length;
                for(int n=0;n<target.Files.Count;n++)
                {
                    if(reuse[n]){WriteLength(-1);continue;}
                    var bytes=verified[n].bytes;WriteLength(bytes.Length);bytes.CopyTo(plain,offset);offset+=bytes.Length;
                }
            }
            var encrypted=EncryptEnvelope(plain,password,DifferentialMagic,DifferentialMaxPlain);
            AtomicFile.WritePortableBytes(destination,encrypted,overwrite:false,
                ()=>MotionDesk.Containers.NativeMigration.RejectReparsePath(destination));
            return new(changed,reused,omitted,encrypted.LongLength);
        }
        catch(JsonException ex){throw new InvalidDataException("Invalid differential backup manifest.",ex);}
        finally
        {
            if(basePlain!=null)CryptographicOperations.ZeroMemory(basePlain);
            if(plain!=null)CryptographicOperations.ZeroMemory(plain);
            if(verified!=null)foreach(var entry in verified)CryptographicOperations.ZeroMemory(entry.bytes);
        }
    }

    internal static SnapshotManifest ImportDifferentialSnapshot(string baseArchive,string differential,string password)
    {
        RequirePassword(password);
        baseArchive=PortablePath(baseArchive);
        differential=PortablePath(differential,DifferentialBackupExtension);
        byte[]? basePlain=null,plain=null;
        try
        {
            var baseBytes=ReadPortableArchive(baseArchive);
            var deltaBytes=ReadPortableArchive(differential,DifferentialMaxArchive);
            plain=DecryptEnvelope(deltaBytes,password,DifferentialMagic,DifferentialMaxArchive);
            if(plain.Length<BaseDigestLength+4||
                !CryptographicOperations.FixedTimeEquals(plain.AsSpan(0,BaseDigestLength),SHA256.HashData(baseBytes)))
                throw new InvalidDataException("The selected full backup is not the exact differential base.");
            basePlain=DecryptPortablePayload(baseBytes,password);
            var (baseManifest,baseParts)=ParsePortablePayload(basePlain);
            var index=IndexFull(baseManifest,baseParts);
            int offset=BaseDigestLength;
            int manifestLength=ReadPortableLength(plain,ref offset,PortableManifestLimit);
            SnapshotManifest target;
            using(var stream=new MemoryStream(plain,offset,manifestLength,writable:false))
                target=ReadSnapshotManifest(stream,null);
            offset+=manifestLength;
            var parts=new List<(bool Base,int Offset,int Length)>();
            long total=0;
            foreach(var entry in target.Files)
            {
                if(plain.Length-offset<4)throw new InvalidDataException("Truncated differential file.");
                int marker=BinaryPrimitives.ReadInt32LittleEndian(plain.AsSpan(offset,4));
                if(marker==-1)
                {
                    offset+=4;
                    if(!index.TryGetValue(entry.RelativePath,out var previous)||
                        !previous.Entry.Sha256.Equals(entry.Sha256,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Differential reference does not match verified base.");
                    parts.Add((true,previous.Offset,previous.Length));total+=previous.Length;
                }
                else
                {
                    int length=ReadPortableLength(plain,ref offset,PortableFileLimit);
                    if(!Convert.ToHexString(SHA256.HashData(plain.AsSpan(offset,length))).Equals(entry.Sha256,StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Differential payload integrity failed.");
                    parts.Add((false,offset,length));total+=length;offset+=length;
                }
                if(total>PortableTotalLimit)throw new InvalidDataException("Reconstructed snapshot quota exceeded.");
            }
            if(offset!=plain.Length)throw new InvalidDataException("Unexpected differential trailing bytes.");
            // Omitted base files are absent from this snapshot, not a deletion
            // instruction. Existing verified restore still never deletes them.
            lock(Sync)return StagePortableSnapshot(target,n=>
            {
                var p=parts[n];return (p.Base?basePlain:plain).AsSpan(p.Offset,p.Length).ToArray();
            },"Imported differential backup: ");
        }
        catch(JsonException ex){throw new InvalidDataException("Invalid differential backup manifest.",ex);}
        finally
        {
            if(basePlain!=null)CryptographicOperations.ZeroMemory(basePlain);
            if(plain!=null)CryptographicOperations.ZeroMemory(plain);
        }
    }
}
