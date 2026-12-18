namespace Izotope.Server.Services;

/// <summary>
/// Атомарная запись файла: сначала во временный файл в том же каталоге, затем
/// <see cref="File.Move(string, string, bool)"/> поверх целевого. Другой процесс
/// никогда не увидит половину JSON.
/// </summary>
internal static class AtomicFile
{
    public static void WriteAllText(string path, string content)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            File.WriteAllText(temp, content);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }
}
