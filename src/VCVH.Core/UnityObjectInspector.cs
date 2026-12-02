using System.Buffers.Binary;
using System.Text;

namespace VCVH.Core;

public sealed record UnityObject(long PathId,int ClassId,string ClassName,long Offset,uint Size,string? Name);
public sealed record SerializedInspection(string Node,uint Format,string UnityVersion,bool TypeTree,int TypeCount,UnityObject[] Objects);
public sealed record BundleObjectReport(string Bundle,SerializedInspection[] Files,int ResourceNodes);

public static class UnityObjectInspector
{
    private const int MaxMetadata=32*1024*1024;
    private const int MaxCount=200000;
    private static readonly UTF8Encoding Utf8=new(false,true);

    public static SerializedInspection InspectSerialized(Stream source,long nodeStart,long nodeSize,string node)
    {
        PackageRules.Require(source.CanSeek&&source.CanRead&&nodeStart>=0&&nodeSize>=48&&nodeStart<=source.Length&&nodeSize<=source.Length-nodeStart,"Invalid serialized node extent.");
        try
        {
            source.Position=nodeStart;
            Span<byte> header=stackalloc byte[48];source.ReadExactly(header);
            uint version=BinaryPrimitives.ReadUInt32BigEndian(header[8..12]);
            PackageRules.Require(version==22,"Only modern serialized format 22 is supported.");
            byte endian=header[16];PackageRules.Require(endian<=1,"Invalid byte order.");
            uint meta=BinaryPrimitives.ReadUInt32BigEndian(header[20..24]);
            ulong fileSize=BinaryPrimitives.ReadUInt64BigEndian(header[24..32]);
            ulong data=BinaryPrimitives.ReadUInt64BigEndian(header[32..40]);
            PackageRules.Require(fileSize==(ulong)nodeSize&&meta>0&&meta<=MaxMetadata&&data>=48UL+meta&&data<=fileSize,"Invalid serialized header sizes.");
            byte[] bytes=new byte[(int)meta];source.ReadExactly(bytes);
            using var metadata=new MemoryStream(bytes,false);
            var r=new MetadataReader(metadata,endian==0);
            string unity=r.String(256);
            r.I32(); // platform
            int treeFlag=r.Byte();PackageRules.Require(treeFlag<=1,"Invalid type tree flag.");
            bool tree=treeFlag!=0;
            int nt=r.Count(MaxCount);var types=new int[nt];
            for(int i=0;i<nt;i++)
            {
                int type=r.I32();types[i]=type;
                PackageRules.Require(r.Byte()<=1,"Invalid stripped type flag.");
                r.Skip(2); // script type index
                if(type==114)r.Skip(16);
                r.Skip(16); // type hash
                if(tree)
                {
                    int nodes=r.Count(MaxCount),strings=r.Count(MaxMetadata);
                    r.Skip(checked((long)nodes*32+strings));
                    int dependencies=r.Count(MaxCount);r.Skip((long)dependencies*4);
                }
            }
            int count=r.Count(MaxCount);
            var objects=new List<UnityObject>(count);
            var ids=new HashSet<long>();
            for(int i=0;i<count;i++)
            {
                r.Align4();
                long id=r.I64(),offset=r.I64();uint size=r.U32();int typeIndex=r.I32();
                PackageRules.Require(ids.Add(id)&&typeIndex>=0&&typeIndex<types.Length&&offset>=0&&
                    (ulong)offset<=fileSize-data&&size<=fileSize-data-(ulong)offset,"Invalid serialized object extent or type.");
                int type=types[typeIndex];long start=(long)data+offset;
                string? name=null;
                // NamedObject prefix for these classes in the observed modern format.
                // The name is informational, never sufficient for selecting a write target.
                if(type is 28 or 49)
                    name=TryReadName(source,nodeStart+start,size,endian==0);
                objects.Add(new(id,type,ClassName(type),start,size,name));
            }
            var ordered=objects.Where(x=>x.Size>0).OrderBy(x=>x.Offset).ToArray();
            for(int i=1;i<ordered.Length;i++)
                PackageRules.Require(ordered[i-1].Offset+ordered[i-1].Size<=ordered[i].Offset,"Overlapping serialized objects.");
            return new(node,version,unity,tree,nt,objects.ToArray());
        }
        catch(EndOfStreamException ex){throw new InvalidDataException("Truncated serialized file.",ex);}
        catch(DecoderFallbackException ex){throw new InvalidDataException("Invalid metadata text.",ex);}
    }
    private static string? TryReadName(Stream source,long start,uint size,bool little)
    {
        if(size<4)return null;
        source.Position=start;
        Span<byte>b=stackalloc byte[4];source.ReadExactly(b);
        int length=little?BinaryPrimitives.ReadInt32LittleEndian(b):BinaryPrimitives.ReadInt32BigEndian(b);
        if(length<0||length>4096||(long)length+4>size)return null;
        byte[] text=new byte[length];source.ReadExactly(text);
        try{return Utf8.GetString(text);}catch(DecoderFallbackException){return null;}
    }
    public static string ClassName(int id)=>id switch
    {
        1=>"GameObject",4=>"Transform",21=>"Material",28=>"Texture2D",43=>"Mesh",48=>"Shader",
        49=>"TextAsset",74=>"AnimationClip",83=>"AudioClip",114=>"MonoBehaviour",
        115=>"MonoScript",142=>"AssetBundle",213=>"Sprite",_=>"Class "+id
    };

    public static BundleObjectReport InspectBundle(Stream input,string bundle)
    {
        string temp=Path.Combine(Path.GetTempPath(),"vcvh-expanded-"+Guid.NewGuid().ToString("N"));
        using var expanded=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,81920,FileOptions.DeleteOnClose);
        var info=UnityFsInspector.Inspect(input,true,expanded);
        expanded.Flush();
        PackageRules.Require(expanded.Length==info.ExpandedBytes,"Expanded stream size mismatch.");
        var result=new List<SerializedInspection>();
        foreach(var node in info.Nodes.Where(n=>(n.Flags&4)!=0))
            result.Add(InspectSerialized(expanded,node.Offset,node.Size,node.Name));
        PackageRules.Require(result.Count>0,"No serialized files identified.");
        return new(bundle,result.ToArray(),info.Nodes.Length-result.Count);
    }

    public static BundleObjectReport[] InspectZip(string path)
    {
        using var archive=new PublicArchive(path);
        var result=new List<BundleObjectReport>();
        foreach(var asset in archive.ReadAnimations())
        {
            string temp=Path.Combine(Path.GetTempPath(),"vcvh-packed-"+Guid.NewGuid().ToString("N"));
            using var packed=new FileStream(temp,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None,81920,FileOptions.DeleteOnClose);
            var entry=archive.Get(asset.Source);
            using(var source=entry.Open())
            {
                byte[] buffer=new byte[81920];long total=0;int n;
                while((n=source.Read(buffer,0,buffer.Length))>0)
                {
                    total+=n;PackageRules.Require(total<=entry.Length,"Bundle exceeds declared size.");
                    packed.Write(buffer,0,n);
                }
                PackageRules.Require(total==entry.Length,"Bundle length mismatch.");
            }
            result.Add(InspectBundle(packed,asset.Bundle));
        }
        return result.ToArray();
    }

    private sealed class MetadataReader(Stream s,bool little)
    {
        public int Byte(){int b=s.ReadByte();if(b<0)throw new EndOfStreamException();return b;}
        public uint U32(){Span<byte>b=stackalloc byte[4];s.ReadExactly(b);return little?BinaryPrimitives.ReadUInt32LittleEndian(b):BinaryPrimitives.ReadUInt32BigEndian(b);}
        public int I32()=>unchecked((int)U32());
        public long I64(){Span<byte>b=stackalloc byte[8];s.ReadExactly(b);return little?BinaryPrimitives.ReadInt64LittleEndian(b):BinaryPrimitives.ReadInt64BigEndian(b);}
        public int Count(int max){int n=I32();PackageRules.Require(n>=0&&n<=max,"Invalid metadata count.");return n;}
        public void Skip(long length){PackageRules.Require(length>=0&&length<=s.Length-s.Position,"Metadata exceeds extent.");s.Position+=length;}
        public void Align4()=>Skip((4-(s.Position&3))&3);
        public string String(int max)
        {
            using var data=new MemoryStream();
            for(int i=0;i<max;i++){int b=Byte();if(b==0)return Utf8.GetString(data.ToArray());data.WriteByte((byte)b);}
            throw new InvalidDataException("Unterminated metadata string.");
        }
    }
}
