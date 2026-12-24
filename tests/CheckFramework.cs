using System;
using System.IO;
using System.Collections.Generic;
using Mono.Cecil;
class Check : IAssemblyResolver
{
    string dir; Dictionary<string,AssemblyDefinition> map = new Dictionary<string,AssemblyDefinition>();
    public AssemblyDefinition Resolve(AssemblyNameReference n) { return Resolve(n,new ReaderParameters()); }
    public AssemblyDefinition Resolve(AssemblyNameReference n, ReaderParameters rp)
    {
        if(!map.ContainsKey(n.Name)) {
            rp.AssemblyResolver=this;
            var p=Path.Combine(dir,n.Name+".dll");
            if(!File.Exists(p)) throw new AssemblyResolutionException(n);
            map[n.Name]=AssemblyDefinition.ReadAssembly(p,rp);
            if(map[n.Name].Name.FullName!=n.FullName) throw new Exception("Assembly mismatch " + n.FullName);
        }
        return map[n.Name];
    }
    public void Dispose() {foreach(var a in map.Values)a.Dispose();}
    public static int Main(string[] args) {
        using (var resolver=new Check(){dir=args[0]})
        using (var module=ModuleDefinition.ReadModule(args[1],new ReaderParameters(){AssemblyResolver=resolver}))
        {
            int bad=0, members=0, types=0, skipped=0;
            foreach(var a in module.AssemblyReferences)
                Console.WriteLine("Ref " + resolver.Resolve(a).Name.FullName);
            foreach(var t in module.GetTypeReferences()) {
                types++;
                if(t.Resolve()==null){Console.WriteLine("UNRESOLVED TYPE " + t.FullName);bad++;}
            }
            foreach(var member in module.GetMemberReferences()) {
                if(member.DeclaringType.IsArray) {skipped++;continue;}
                if(member.Resolve()==null) {Console.WriteLine("UNRESOLVED MEMBER " + member.FullName);bad++;}
                members++;
            }
            Console.WriteLine("Checked {0} types, {1} member refs, skipped {2} runtime arrays. Unresolved {3}.",types,members,skipped,bad);
            return bad;
        }
    }
}
