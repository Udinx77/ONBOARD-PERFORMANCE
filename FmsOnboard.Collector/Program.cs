using FmsOnboard.Collector;
using FmsOnboard.Core;

AppConfig cfg;
try
{
    cfg = AppConfig.FromEnv();
}
catch (Exception ex)
{
    Console.Error.WriteLine($"Konfigurasi gagal dimuat: {ex.Message}");
    Environment.ExitCode = 1;
    return;
}

Directory.CreateDirectory(cfg.BaseDir);
var lockPath = Path.Combine(cfg.BaseDir, "collector.lock");
FileStream lockStream;
try
{
    lockStream = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
}
catch (IOException)
{
    Console.Error.WriteLine($"Collector sudah berjalan (lock aktif: {lockPath}).");
    Environment.ExitCode = 1;
    return;
}
using var _ = lockStream;

if (!File.Exists(cfg.MachineQueryFile))
{
    Console.Error.WriteLine($"File query tidak ditemukan: {cfg.MachineQueryFile}");
    Environment.ExitCode = 1;
    return;
}

if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SQL_CONNECTION_STRING"))
    && string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("SQL_USERNAME"))
    && !string.Equals(Environment.GetEnvironmentVariable("SQL_TRUSTED_CONNECTION"), "true", StringComparison.OrdinalIgnoreCase))
{
    Console.Error.WriteLine("Peringatan: kredensial SQL di .env kosong; query SQL Server akan gagal.");
}

var dbDir = Path.GetDirectoryName(Path.GetFullPath(cfg.DbFile));
if (!string.IsNullOrEmpty(dbDir))
    Directory.CreateDirectory(dbDir);

DatabaseService.InitializeDb(cfg.DbFile);

var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings
{
    Args = args,
    ContentRootPath = cfg.BaseDir
});
builder.Services.AddSingleton(cfg);
builder.Services.AddHostedService<CollectorWorker>();

var host = builder.Build();
host.Run();