using Microsoft.Data.Sqlite;

namespace DocuBeacon.Tests.Fixtures;

/// <summary>A path for a SQLite file in its own temporary folder, which is deleted with everything in it.</summary>
public sealed class TempDatabase : IDisposable
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("docubeacon-tests-");

    public string FilePath => Path.Combine(_folder.FullName, "test.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools(); // Windows can't delete a file that a pooled connection holds open.
        _folder.Refresh();
        if (_folder.Exists)
        {
            _folder.Delete(recursive: true);
        }
    }
}
