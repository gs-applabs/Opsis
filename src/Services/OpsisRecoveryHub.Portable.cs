using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;

namespace MotionDesk.Services;

public static partial class OpsisRecoveryHub
{
    // One authenticated, bounded, self-contained file. The version fixes the
    // KDF and envelope parameters; attacker-supplied iteration counts are never
    // executed. No compression, ZIP extraction, scripts or executable payloads.
    internal const string PortableBackupExtension=".opsisbackup";
    private static readonly byte[] PortableMagic="OPSISBKP1"u8.ToArray();
    private const int PortableSalt=16,PortableNonce=12,PortableTag=16,PortableHeader=9+PortableSalt+PortableNonce;
    private const int PortableRounds=600_000,PortableManifestLimit=128*1024,PortableFileLimit=4*1024*1024,
        PortableTotalLimit=24*1024*1024,PortableMaxPlain=4+PortableManifestLimit+600*4+PortableTotalLimit;
    private const int PortableMaxArchive=PortableHeader+PortableMaxPlain+PortableTag;

    internal static bool ValidPortablePassword(string? password)=>
        password is {Length:>=12 and <=128}&&!string.IsNullOrWhiteSpace(password);

    private static void RequirePassword(string password)
    {
        if(!ValidPortablePassword(password))throw new ArgumentException("Choose a passphrase of 12–128 characters.");
    }

    private static string PortablePath(string path,string extension=PortableBackupExtension)
    {
        path=Path.GetFullPath(path);
        if(!Path.GetExtension(path).Equals(extension,StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Expected a "+extension+" file.");
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        return path;
    }

    // Internal seam shared with the authenticated-malformed-payload regression.
    // Always use a new random salt and nonce, and authenticate the header.
    internal static byte[] EncryptPortablePayload(byte[] plain,string password)=>
        EncryptEnvelope(plain,password,PortableMagic,PortableMaxPlain);

    private static byte[] EncryptEnvelope(byte[] plain,string password,byte[] magic,int maximumPlain)
    {
        RequirePassword(password);
        if(plain.Length<4||plain.Length>maximumPlain)throw new InvalidDataException("Portable backup size exceeded.");
        var archive=new byte[PortableHeader+plain.Length+PortableTag];
        magic.CopyTo(archive,0);
        RandomNumberGenerator.Fill(archive.AsSpan(PortableMagic.Length,PortableSalt+PortableNonce));
        var salt=archive.AsSpan(PortableMagic.Length,PortableSalt);
        var nonce=archive.AsSpan(PortableMagic.Length+PortableSalt,PortableNonce);
        var key=Rfc2898DeriveBytes.Pbkdf2(password,salt.ToArray(),PortableRounds,HashAlgorithmName.SHA256,32);
        try
        {
            using var aes=new AesGcm(key,PortableTag);
            aes.Encrypt(nonce,plain,archive.AsSpan(PortableHeader,plain.Length),
                archive.AsSpan(PortableHeader+plain.Length,PortableTag),archive.AsSpan(0,PortableHeader));
            return archive;
        }
        finally{CryptographicOperations.ZeroMemory(key);}
    }

    private static byte[] DecryptPortablePayload(byte[] archive,string password)=>
        DecryptEnvelope(archive,password,PortableMagic,PortableMaxArchive);

    private static byte[] DecryptEnvelope(byte[] archive,string password,byte[] magic,int maximumArchive)
    {
        RequirePassword(password);
        if(archive.Length<PortableHeader+4+PortableTag||archive.Length>maximumArchive||
            !archive.AsSpan(0,magic.Length).SequenceEqual(magic))
            throw new InvalidDataException("Unsupported or damaged portable backup.");
        var salt=archive.AsSpan(PortableMagic.Length,PortableSalt);
        var nonce=archive.AsSpan(PortableMagic.Length+PortableSalt,PortableNonce);
        var key=Rfc2898DeriveBytes.Pbkdf2(password,salt.ToArray(),PortableRounds,HashAlgorithmName.SHA256,32);
        var plain=new byte[archive.Length-PortableHeader-PortableTag];
        try
        {
            using var aes=new AesGcm(key,PortableTag);
            aes.Decrypt(nonce,archive.AsSpan(PortableHeader,plain.Length),archive.AsSpan(PortableHeader+plain.Length,PortableTag),
                plain,archive.AsSpan(0,PortableHeader));
            return plain;
        }
        catch(CryptographicException)
        {
            CryptographicOperations.ZeroMemory(plain);
            throw new InvalidDataException("Incorrect passphrase or damaged portable backup.");
        }
        finally{CryptographicOperations.ZeroMemory(key);}
    }

    private static byte[] ReadPortableArchive(string path,int maximumArchive=PortableMaxArchive)
    {
        using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(path);
        if(stream.Length<PortableHeader+4+PortableTag||stream.Length>maximumArchive)
            throw new InvalidDataException("Portable backup file size is invalid.");
        var bytes=new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        if(stream.ReadByte()!=-1)throw new IOException("Portable backup changed during read.");
        return bytes;
    }

    internal static void ExportEncryptedSnapshot(string id,string destination,string password)
    {
        RequirePassword(password);
        destination=PortablePath(destination);
        if(File.Exists(destination)||Directory.Exists(destination))throw new IOException("Choose a new backup file; existing files are not overwritten.");
        byte[]? plain=null;
        List<(byte[] bytes,string dest,string relative)>? verified=null;
        try
        {
            lock(Sync)
            {
                var manifest=ReadSnapshotManifest(id);
                verified=ReadVerifiedRestore(manifest);
                var manifestBytes=JsonSerializer.SerializeToUtf8Bytes(manifest);
                if(manifestBytes.Length>PortableManifestLimit)throw new InvalidDataException("Portable manifest quota exceeded.");
                int length=4+manifestBytes.Length+verified.Sum(x=>4+x.bytes.Length);
                if(length>PortableMaxPlain)throw new InvalidDataException("Portable backup quota exceeded.");
                plain=new byte[length];
                int offset=0;
                void Append(byte[] bytes)
                {
                    BinaryPrimitives.WriteInt32LittleEndian(plain.AsSpan(offset,4),bytes.Length);
                    offset+=4;
                    bytes.CopyTo(plain,offset);offset+=bytes.Length;
                }
                Append(manifestBytes);
                foreach(var item in verified)Append(item.bytes);
            }
            var encrypted=EncryptPortablePayload(plain,password);
            AtomicFile.WritePortableBytes(destination,encrypted,overwrite:false,
                ()=>MotionDesk.Containers.NativeMigration.RejectReparsePath(destination));
        }
        finally
        {
            if(plain!=null)CryptographicOperations.ZeroMemory(plain);
            if(verified!=null)foreach(var entry in verified)CryptographicOperations.ZeroMemory(entry.bytes);
        }
    }

    private static int ReadPortableLength(byte[] plain,ref int offset,int maximum)
    {
        if(offset<0||plain.Length-offset<4)throw new InvalidDataException("Truncated portable backup.");
        int length=BinaryPrimitives.ReadInt32LittleEndian(plain.AsSpan(offset,4));
        offset+=4;
        if(length<0||length>maximum||length>plain.Length-offset)
            throw new InvalidDataException("Invalid portable backup payload length.");
        return length;
    }

    private static (SnapshotManifest Manifest,List<(int Offset,int Length)> Parts) ParsePortablePayload(byte[] plain)
    {
        int offset=0;
        int manifestLength=ReadPortableLength(plain,ref offset,PortableManifestLimit);
        SnapshotManifest manifest;
        using(var stream=new MemoryStream(plain,offset,manifestLength,writable:false))
            manifest=ReadSnapshotManifest(stream,null);
        offset+=manifestLength;
        var parts=new List<(int Offset,int Length)>();
        long total=0;
        foreach(var entry in manifest.Files)
        {
            int length=ReadPortableLength(plain,ref offset,PortableFileLimit);
            total+=length;
            if(total>PortableTotalLimit||
                !Convert.ToHexString(SHA256.HashData(plain.AsSpan(offset,length))).Equals(entry.Sha256,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Portable backup integrity or quota verification failed.");
            parts.Add((offset,length));offset+=length;
        }
        if(offset!=plain.Length)throw new InvalidDataException("Unexpected trailing portable backup data.");
        return (manifest,parts);
    }

    // Import stages a new ordinary local snapshot only. It never writes live
    // settings, applies a profile, launches a process or trusts archive paths
    // outside the existing exact RecoveryHub allowlist. The user must review
    // and confirm separately through the existing restore owner.
    internal static SnapshotManifest ImportEncryptedSnapshot(string source,string password)
    {
        RequirePassword(password);
        source=PortablePath(source);
        var plain=DecryptPortablePayload(ReadPortableArchive(source),password);
        try
        {
            lock(Sync)
            {
                var (manifest,parts)=ParsePortablePayload(plain);
                return StagePortableSnapshot(manifest,n=>
                {
                    var part=parts[n];
                    return plain.AsSpan(part.Offset,part.Length).ToArray();
                },"Imported portable backup: ");
            }
        }
        catch(JsonException ex){throw new InvalidDataException("Invalid portable backup manifest.",ex);}
        finally{CryptographicOperations.ZeroMemory(plain);}
    }

    // Called only under Sync, after every payload/digest is verified.
    private static SnapshotManifest StagePortableSnapshot(SnapshotManifest manifest,Func<int,byte[]> readPart,string reasonPrefix)
    {
        string originalId=manifest.Id;
        manifest.Id=DateTime.UtcNow.ToString("yyyyMMddHHmmss")+"-"+Guid.NewGuid().ToString("N")[..10];
        manifest.Reason=reasonPrefix+originalId;
        // Keep the source backup's recorded time and Windows build.
        // Neither password authentication nor build text proves
        // provenance, schema migration or compatibility.
        var manifestBytes=JsonSerializer.SerializeToUtf8Bytes(manifest);
        if(manifestBytes.Length>PortableManifestLimit)throw new InvalidDataException("Imported manifest quota exceeded.");
        var directory=Path.Combine(SnapshotsRoot,manifest.Id);
        MotionDesk.Containers.NativeMigration.RejectReparsePath(directory);
        if(Directory.Exists(directory)||File.Exists(directory))throw new IOException("Snapshot identity collision.");
        Directory.CreateDirectory(directory);
        for(int n=0;n<manifest.Files.Count;n++)
        {
            var entry=manifest.Files[n];
            var destination=Path.Combine(directory,"files",entry.RelativePath.Replace('/',Path.DirectorySeparatorChar));
            MotionDesk.Containers.NativeMigration.RejectReparsePath(destination);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            var bytes=readPart(n);
            try
            {
                AtomicFile.WritePortableBytes(destination,bytes,overwrite:false,
                    ()=>MotionDesk.Containers.NativeMigration.RejectReparsePath(destination));
                if(!Sha(destination).Equals(entry.Sha256,StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Imported snapshot file readback failed.");
            }
            finally{CryptographicOperations.ZeroMemory(bytes);}
        }
        // Manifest last: incomplete imports are never admitted by List.
        var target=Path.Combine(directory,"manifest.json");
        AtomicFile.WritePortableBytes(target,manifestBytes,overwrite:false,
            ()=>MotionDesk.Containers.NativeMigration.RejectReparsePath(target));
        return ReadSnapshotManifest(manifest.Id);
    }
}
