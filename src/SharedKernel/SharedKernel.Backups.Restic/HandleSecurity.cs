using System.Runtime.Versioning;
using System.Security.AccessControl;
using Microsoft.Win32.SafeHandles;

namespace SharedKernel.Backups.Restic;

/// <summary>The owner and the access rules of an open file or directory, read from its handle and not from its path.</summary>
/// <param name="handle">The handle.</param>
/// <param name="isDirectory">Whether the handle is a directory.</param>
[SupportedOSPlatform("windows")]
internal sealed class HandleSecurity(SafeFileHandle handle, bool isDirectory)
    : ObjectSecurity<FileSystemRights>(isDirectory, ResourceType.FileObject, handle, AccessControlSections.Owner | AccessControlSections.Access);
