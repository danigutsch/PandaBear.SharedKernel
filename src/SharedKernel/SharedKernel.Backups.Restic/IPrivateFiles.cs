namespace SharedKernel.Backups.Restic;

/// <summary>The calls that write files of one account, whose access rules give access to nobody else from the creation on. <see cref="WindowsCredentialFile"/> decides what is written.</summary>
internal interface IPrivateFiles
{
    /// <summary>Creates a directory.</summary>
    void CreateDirectory(string path);

    /// <summary>Opens a file, or creates it when it is missing, so that nobody else can open it until the result is disposed.</summary>
    /// <exception cref="IOException">Another process has the file open.</exception>
    IDisposable Lock(string path);

    /// <summary>Creates a file and writes its content to the disk. It leaves no file behind when it fails.</summary>
    /// <exception cref="IOException">The file exists or cannot be written.</exception>
    /// <exception cref="InvalidOperationException">The file system does not keep other accounts out. Nothing was written.</exception>
    void Create(string path, ReadOnlySpan<byte> content);

    /// <summary>Puts a file with its access rules in the place of another one at once.</summary>
    void Replace(string source, string destination);

    /// <summary>Deletes a file.</summary>
    void Delete(string path);
}
