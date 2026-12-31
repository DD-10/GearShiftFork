using System;
using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;

namespace GearShift.Services;

// Rutas de datos: en portátil junto al exe; en instalado en %AppData%/%ProgramData%\GearShift.
// Cada entrega usa su propia carpeta. No buscamos respaldos en la otra: al pasar de
// portátil a instalada no sabemos dónde estaba antes y podríamos restaurar cosas de otro equipo.
public static class AppDataPaths
{
    public const string FolderName = "GearShift";

    public static string UserDirectory => AppMode.IsPortable
        ? AppMode.ExeDirectory
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), FolderName);

    public static string SharedDirectory => AppMode.IsPortable
        ? AppMode.ExeDirectory
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), FolderName);

    /// <summary>
    /// Los respaldos de %ProgramData%\GearShift se restauran como administrador: solo los
    /// administradores y el sistema pueden escribir ahí. Sin esto, cualquier usuario puede crear
    /// archivos en la carpeta. La portátil no se toca: la carpeta es del usuario.
    /// </summary>
    public static void SecureSharedDirectory()
    {
        if (AppMode.IsPortable) return;
        try
        {
            var admins = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
            var security = new DirectorySecurity();
            security.SetOwner(admins);
            security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
            void Allow(IdentityReference who, FileSystemRights rights) => security.AddAccessRule(new FileSystemAccessRule(
                who, rights, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                PropagationFlags.None, AccessControlType.Allow));
            Allow(admins, FileSystemRights.FullControl);
            Allow(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), FileSystemRights.FullControl);
            Allow(new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null), FileSystemRights.ReadAndExecute);

            var directory = new DirectoryInfo(SharedDirectory);
            // Un enlace llevaría estos permisos a otra carpeta.
            if (directory.Exists && directory.Attributes.HasFlag(FileAttributes.ReparsePoint)) return;
            if (!directory.Exists) { directory.Create(security); return; }

            var current = directory.GetAccessControl();
            if (current.AreAccessRulesProtected && admins.Equals(current.GetOwner(typeof(SecurityIdentifier)))) return;
            directory.SetAccessControl(security);

            // Quien creó un archivo antes sigue siendo su dueño y podría cambiarle los permisos:
            // lo que ya hubiera pasa a los administradores y solo hereda los de la carpeta.
            var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };
            foreach (var entry in directory.EnumerateFileSystemInfos("*", options))
            {
                FileSystemSecurity inherited = entry is DirectoryInfo ? new DirectorySecurity() : new FileSecurity();
                inherited.SetOwner(admins);
                inherited.SetAccessRuleProtection(isProtected: false, preserveInheritance: false);
                if (entry is DirectoryInfo sub) sub.SetAccessControl((DirectorySecurity)inherited);
                else ((FileInfo)entry).SetAccessControl((FileSecurity)inherited);
            }
        }
        catch (Exception ex)
        {
            EngineLog.Write("[DATOS] No se pudieron proteger los permisos de la carpeta de respaldos: " + ex.Message);
        }
    }

    public static string ResolveSharedFile(string fileName) => Path.Combine(SharedDirectory, fileName);
}
