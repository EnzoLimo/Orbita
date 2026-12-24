using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Orbita
{
    // Shared with the .NET Framework installer. Never fall back to the system drive.
    internal static class OrbitaStorage
    {
        internal const string Root=@"D:\Orbita";
        internal const string ApplicationFolder=Root+@"\Aplicacion";

        internal static void EnsureFolder(string path)
        {
            var dir=new DirectoryInfo(path);
            if(!dir.Root.Exists)throw new InvalidDataException("Conecta el disco D para usar Órbita.");
            if(dir.Parent!=null)
            {
                EnsureFolder(dir.Parent.FullName);
                if(!Directory.Exists(dir.FullName))
                {
                    if(string.Equals(dir.FullName,Root,StringComparison.OrdinalIgnoreCase))dir.Create(PrivateAccess());
                    else Directory.CreateDirectory(dir.FullName);
                }
            }
            // DirectoryInfo in .NET Framework can still report the pre-create attributes.
            if((File.GetAttributes(dir.FullName)&FileAttributes.ReparsePoint)!=0)
                throw new InvalidDataException("La carpeta de Órbita no debe estar redirigida. Revisa "+dir.FullName);
        }

        private static DirectorySecurity PrivateAccess()
        {
            var acl=new DirectorySecurity();
            acl.SetAccessRuleProtection(true,false);
            using(var identity=WindowsIdentity.GetCurrent())
            {
                if(identity.User==null)throw new UnauthorizedAccessException("Cuenta de Windows desconocida.");
                foreach(var sid in new[]{identity.User,new SecurityIdentifier(WellKnownSidType.LocalSystemSid,null),
                    new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid,null)})
                    acl.AddAccessRule(new FileSystemAccessRule(sid,FileSystemRights.FullControl,
                        InheritanceFlags.ContainerInherit|InheritanceFlags.ObjectInherit,PropagationFlags.None,AccessControlType.Allow));
            }
            return acl;
        }

#if NET
        private static SecurityIdentifier CurrentUser()
        {
            using var identity=WindowsIdentity.GetCurrent();
            return identity.User??throw new UnauthorizedAccessException("No se pudo identificar la cuenta de Windows.");
        }
        internal static readonly string Data=Path.Combine(Root,"Datos",CurrentUser().Value);
        internal static string Profile=>Path.Combine(Data,"1.3");

        internal static void Start()
        {
            var previous=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Orbita-ChatGPT");
            PrepareProfile(previous,Data);
            var temp=Path.Combine(Data,"Temp");
            EnsureFolder(temp);
            Environment.SetEnvironmentVariable("TEMP",temp);
            Environment.SetEnvironmentVariable("TMP",temp);
        }

        internal static void PrepareProfile(string previous,string destination)
        {
            var parent=Path.GetDirectoryName(destination)!;
            EnsureFolder(parent);
            if(Directory.Exists(destination))
            {
                EnsureFolder(destination);
                return;
            }

            // Publish an entire per-user profile at once. A failed copy can be retried.
            var stage=new DirectoryInfo(Path.Combine(parent,".migrando-"+Guid.NewGuid().ToString("N")));
            stage.Create(PrivateAccess());
            try
            {
                if(Directory.Exists(previous)&&(File.GetAttributes(previous)&FileAttributes.ReparsePoint)==0)
                {
                    foreach(var name in new[]{"1.3","auth","providers","Agents","perfil.dat","perfil.dat.respaldo"})
                    {
                        string path=Path.Combine(previous,name);
                        if(File.Exists(path)||Directory.Exists(path))CopyEntry(path,Path.Combine(stage.FullName,name));
                    }
                }
                Directory.Move(stage.FullName,destination);
            }
            finally
            {
                if(Directory.Exists(stage.FullName))Directory.Delete(stage.FullName,true);
            }
        }

        private static void CopyEntry(string source,string target)
        {
            var flags=File.GetAttributes(source);
            if((flags&FileAttributes.ReparsePoint)!=0)return;
            if((flags&FileAttributes.Directory)==0)
            {
                if(!source.EndsWith(".tmp",StringComparison.OrdinalIgnoreCase))File.Copy(source,target);
                return;
            }
            Directory.CreateDirectory(target);
            foreach(var entry in Directory.EnumerateFileSystemEntries(source))
                CopyEntry(entry,Path.Combine(target,Path.GetFileName(entry)));
        }
#endif
    }
}
