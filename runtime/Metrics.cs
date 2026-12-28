using System;
using System.IO.MemoryMappedFiles;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Threading;
using System.Globalization;
using System.Linq;

namespace Z3 {
 // A single producer writes fixed-width numeric events. The desktop only reads and
 // checks them; data on this channel can never change a worker configuration.
 internal sealed class Metrics : IDisposable {
    const int Slots=2048, Length=8+Slots*8;
    readonly MemoryMappedFile mapping;
    readonly MemoryMappedViewAccessor view;
    int cursor;
    public Metrics(string prefix,SecurityIdentifier user){
        if(user==null){
            mapping=MemoryMappedFile.OpenExisting(prefix+".counts",MemoryMappedFileRights.ReadWrite);
        }else{
            var acl=new MemoryMappedFileSecurity();
            var admins=new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null);
            acl.SetAccessRuleProtection(true,false);
            acl.AddAccessRule(new AccessRule<MemoryMappedFileRights>(user,MemoryMappedFileRights.FullControl,AccessControlType.Allow));
            acl.AddAccessRule(new AccessRule<MemoryMappedFileRights>(admins,MemoryMappedFileRights.ReadWrite,AccessControlType.Allow));
            mapping=MemoryMappedFile.CreateNew(prefix+".counts",Length,MemoryMappedFileAccess.ReadWrite,
                MemoryMappedFileOptions.None,acl,System.IO.HandleInheritability.None);
        }
        try{view=mapping.CreateViewAccessor(0,Length,MemoryMappedFileAccess.ReadWrite);}
        catch{mapping.Dispose();throw;}
    }
    static bool Valid(int type,int group,int value){
        if(type>=4&&type<=6)return group==-1&&value==0;
        return type>=0&&type<=3&&group>=-1&&group<Catalog.Items.Length&&value>=0&&value<Catalog.Names.Length;
    }
    internal static int[] Pool(string spec){
        if(string.IsNullOrWhiteSpace(spec))return new int[0];
        return spec.Split(',').Select(v=>int.Parse(v.Trim(),CultureInfo.InvariantCulture)).ToArray();
    }
    internal static bool Parse(string line,int[] choices,out int type,out int group,out int value){
        type=group=value=0;
        if(line==null||line.Length>48||!line.StartsWith("Z3|",StringComparison.Ordinal))return false;
        string[] fields=line.Split('|');
        if(fields.Length!=4||!int.TryParse(fields[1],out type)||!int.TryParse(fields[2],out group)||
            !int.TryParse(fields[3],out value))return false;
        if(type>=0&&type<4){
           if(value<=0||value>choices.Length)return false;
           value=choices[value-1];
        }
        return Valid(type,group,value);
    }
    internal void Write(string line,int[] choices){
        int kind,group,id;
        if(!Parse(line,choices,out kind,out group,out id))return;
        int n=cursor+1;
        if(n<=0)return;
        long offset=8+(n%Slots)*8;
        view.Write(offset,0);
        view.Write(offset+4,(kind<<24)|((group+1)<<16)|id);
        Thread.MemoryBarrier();
        view.Write(offset,n);view.Write(0,n);cursor=n;
    }
    internal void Drain(Action<int,int,int> receive){
        int latest=view.ReadInt32(0);
        if(latest<=cursor)return;
        cursor=Math.Max(cursor,latest-Slots);
        while(cursor<latest){
            int n=cursor+1;
            long offset=8+(n%Slots)*8;
            cursor=n;
            if(view.ReadInt32(offset)!=n)continue;
            int bits=view.ReadInt32(offset+4);
            Thread.MemoryBarrier();
            if(view.ReadInt32(offset)!=n)continue;
            int type=(bits>>24)&255,group=((bits>>16)&255)-1,id=bits&65535;
            if(receive!=null&&Valid(type,group,id))receive(group,id,type);
        }
    }
    public void Dispose(){view.Dispose();mapping.Dispose();}
 }
}
