using System.Buffers.Binary;
using System.Text;

namespace VCVH.Core;

public sealed record UnityNode(string Name,long Offset,long Size,uint Flags);
public sealed record UnityBlock(uint Uncompressed,uint Compressed,ushort Flags);
public sealed record UnityInspection(uint Format,string UnityVersion,long StoredBytes,long ExpandedBytes,
    uint Flags,int BlockCount,bool BlocksVerified,UnityNode[] Nodes);

public static class UnityFsInspector
{
    private const int MaxTable=32*1024*1024;
    private const int MaxBlock=64*1024*1024;
    private const long MaxExpanded=2L*1024*1024*1024;
    private static readonly UTF8Encoding Utf8=new(false,true);
    public static UnityInspection Inspect(Stream input,bool verifyBlocks=true,Stream? expandedOutput=null)
    {
        PackageRules.Require(input.CanRead&&input.CanSeek,"Seekable stream required.");
        PackageRules.Require(expandedOutput==null||(verifyBlocks&&expandedOutput.CanWrite&&!ReferenceEquals(input,expandedOutput)),"Invalid expansion destination.");
        try
        {
            input.Position=0;
            PackageRules.Require(ReadString(input,16)=="UnityFS","Not a UnityFS archive.");
            uint format=U32(input);
            PackageRules.Require(format is 6 or 7 or 8,"Unsupported UnityFS version.");
            ReadString(input,256);
            string unity=ReadString(input,256);
            ulong declared=U64(input);
            uint compressed=U32(input),expanded=U32(input),flags=U32(input);
            PackageRules.Require(declared==(ulong)input.Length&&declared<=(ulong)PackageRules.MaxEntryBytes,
                "Invalid bundle size.");
            PackageRules.Require(compressed>0&&expanded>0&&compressed<=MaxTable&&expanded<=MaxTable,
                "Metadata exceeds bounds.");
            PackageRules.Require((flags&0x40)!=0,"Separate directory tables unsupported.");
            PackageRules.Require((flags&~0x2ffu)==0,"Unsupported UnityFS flags.");
            if(format>=7)input.Position=Align(input.Position);
            long headerEnd=input.Position;
            bool atEnd=(flags&0x80)!=0;
            long tableStart=atEnd?input.Length-compressed:headerEnd;
            PackageRules.Require(tableStart>=headerEnd&&tableStart<=input.Length-compressed,"Invalid metadata offset.");
            input.Position=tableStart;
            byte[] table=Decode(ReadBytes(input,(int)compressed),(int)expanded,(int)(flags&63));
            long dataStart=atEnd?headerEnd:tableStart+compressed;
            if((flags&0x200)!=0)dataStart=Align(dataStart);
            long dataEnd=atEnd?tableStart:input.Length;
            PackageRules.Require(dataStart<=dataEnd,"Invalid data range.");
            using var info=new MemoryStream(table,false);
            ReadBytes(info,16); // Stored metadata hash, not treated as authenticated integrity.
            uint count=U32(info);
            PackageRules.Require(count>0&&count<=100000&&count<=(info.Length-info.Position)/10,"Invalid block count.");
            var blocks=new List<UnityBlock>();
            long stored=0,total=0;
            for(int i=0;i<count;i++)
            {
                uint u=U32(info),c=U32(info);ushort f=U16(info);
                PackageRules.Require(u>0&&c>0&&u<=MaxBlock&&c<=MaxBlock&&(f&63) is 0 or 2 or 3,
                    "Unsupported or oversized block.");
                stored+=c;total+=u;
                PackageRules.Require(total<=MaxExpanded&&stored<=dataEnd-dataStart,"Block extent exceeds bounds.");
                blocks.Add(new(u,c,f));
            }
            PackageRules.Require(stored==dataEnd-dataStart,"Block sizes do not match data range.");
            uint nodeCount=U32(info);
            PackageRules.Require(nodeCount>0&&nodeCount<=100000&&nodeCount<=(info.Length-info.Position)/21,"Invalid node count.");
            var nodes=new List<UnityNode>();
            var names=new HashSet<string>(StringComparer.Ordinal);
            for(int i=0;i<nodeCount;i++)
            {
                ulong offset=U64(info),size=U64(info);uint f=U32(info);
                string name=ReadString(info,4096);
                PackageRules.Require(name.Length>0&&names.Add(name)&&offset<=(ulong)total&&size<=(ulong)total-offset,
                    "Invalid directory entry.");
                nodes.Add(new(name,(long)offset,(long)size,f));
            }
            PackageRules.Require(info.Position==info.Length,"Unexpected metadata bytes.");
            if(verifyBlocks)
            {
                input.Position=dataStart;
                foreach(var b in blocks)
                {
                    byte[] decoded=Decode(ReadBytes(input,(int)b.Compressed),(int)b.Uncompressed,b.Flags&63);
                    expandedOutput?.Write(decoded);
                }
                PackageRules.Require(input.Position==dataEnd,"Block stream length mismatch.");
            }
            return new(format,unity,input.Length,total,flags,blocks.Count,verifyBlocks,nodes.ToArray());
        }
        catch(EndOfStreamException ex){throw new InvalidDataException("Truncated UnityFS archive.",ex);}
        catch(DecoderFallbackException ex){throw new InvalidDataException("Invalid metadata string.",ex);}
    }

    public static IReadOnlyList<object> InspectZip(string path,bool verifyBlocks=true)
    {
        using var archive=new PublicArchive(path);
        var result=new List<object>();
        foreach(var asset in archive.ReadAnimations())
        {
            // ZIP streams may not seek. Copy one asset at a time to a private temporary file.
            string temp=Path.Combine(Path.GetTempPath(),"vcvh-unity-"+Guid.NewGuid().ToString("N"));
            try
            {
                using var file=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,81920,FileOptions.DeleteOnClose);
                var entry=archive.Get(asset.Source);
                using(var source=entry.Open())
                {
                    byte[] buffer=new byte[81920];long total=0;int n;
                    while((n=source.Read(buffer,0,buffer.Length))>0)
                    {
                        total+=n;PackageRules.Require(total<=entry.Length,"ZIP payload exceeds declared size.");
                        file.Write(buffer,0,n);
                    }
                    PackageRules.Require(total==entry.Length,"ZIP payload length mismatch.");
                }
                result.Add(new{asset.Bundle,Inspection=Inspect(file,verifyBlocks)});
            }
            finally{if(File.Exists(temp))File.Delete(temp);}
        }
        return result;
    }

    private static long Align(long x)=>(x+15)&~15L;
    private static byte[] ReadBytes(Stream s,int length){byte[] bytes=new byte[length];s.ReadExactly(bytes);return bytes;}
    private static uint U32(Stream s){Span<byte>b=stackalloc byte[4];s.ReadExactly(b);return BinaryPrimitives.ReadUInt32BigEndian(b);}
    private static ulong U64(Stream s){Span<byte>b=stackalloc byte[8];s.ReadExactly(b);return BinaryPrimitives.ReadUInt64BigEndian(b);}
    private static ushort U16(Stream s){Span<byte>b=stackalloc byte[2];s.ReadExactly(b);return BinaryPrimitives.ReadUInt16BigEndian(b);}
    private static string ReadString(Stream s,int limit)
    {
        using var b=new MemoryStream();
        for(int i=0;i<limit;i++)
        {
            int x=s.ReadByte();if(x<0)throw new EndOfStreamException();
            if(x==0)return Utf8.GetString(b.ToArray());
            b.WriteByte((byte)x);
        }
        throw new InvalidDataException("Unterminated metadata string.");
    }

    // Raw LZ4 block decoder, based on the published format; no executable content is loaded.
    public static byte[] Decode(byte[] input,int length,int codec)
    {
        PackageRules.Require(length>=0&&length<=MaxBlock,"Decoded length exceeds limit.");
        if(codec==0)
        {
            PackageRules.Require(input.Length==length,"Uncompressed block length mismatch.");return input;
        }
        PackageRules.Require(codec is 2 or 3,"Unsupported compression codec (LZMA not supported).");
        byte[] output=new byte[length];int r=0,w=0;
        int Extend(int value)
        {
            if(value!=15)return value;
            int b;
            do
            {
                PackageRules.Require(r<input.Length,"Truncated LZ4 length.");
                b=input[r++];PackageRules.Require(value<=length-b,"LZ4 length exceeds limit.");value+=b;
            }while(b==255);
            return value;
        }
        while(r<input.Length)
        {
            int token=input[r++];
            int literals=Extend(token>>4);
            PackageRules.Require(literals<=input.Length-r&&literals<=output.Length-w,"LZ4 literal extent invalid.");
            input.AsSpan(r,literals).CopyTo(output.AsSpan(w));r+=literals;w+=literals;
            if(r==input.Length)break;
            PackageRules.Require(input.Length-r>=2,"Truncated LZ4 offset.");
            int offset=input[r]|(input[r+1]<<8);r+=2;
            PackageRules.Require(offset>0&&offset<=w,"Invalid LZ4 match offset.");
            int match=Extend(token&15)+4;
            PackageRules.Require(match<=output.Length-w,"LZ4 match extent invalid.");
            for(int i=0;i<match;i++)output[w+i]=output[w+i-offset];
            w+=match;
        }
        PackageRules.Require(w==output.Length&&r==input.Length,"LZ4 decoded size mismatch.");
        return output;
    }
}
