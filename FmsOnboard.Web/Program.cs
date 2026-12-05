using System.Globalization;
using System.Text.RegularExpressions;
using FmsOnboard.Core;
using FmsOnboard.Web;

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

var dbDir = Path.GetDirectoryName(Path.GetFullPath(cfg.DbFile));
if (!string.IsNullOrEmpty(dbDir))
    Directory.CreateDirectory(dbDir);
DatabaseService.InitializeDb(cfg.DbFile);

var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = cfg.BaseDir
});
builder.WebHost.UseUrls($"http://{cfg.Host}:{cfg.Port}");

var allowedOrigins = cfg.CorsAllowedOrigins
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    .Where(o => Uri.TryCreate(o, UriKind.Absolute, out _))
    .ToArray();

if (allowedOrigins.Length > 0)
{
    builder.Services.AddCors(options =>
    {
        options.AddDefaultPolicy(policy =>
            policy.WithOrigins(allowedOrigins)
                  .AllowAnyHeader()
                  .WithMethods("GET", "POST"));
    });
}

builder.Services.AddSingleton(cfg);
builder.Services.AddSingleton<TelemetrySnapshotStore>();
builder.Services.AddRazorPages();
builder.Services.AddSignalR(o =>
{
    o.MaximumReceiveMessageSize = 256 * 1024;
});
builder.Services.AddHostedService<DashboardUpdaterService>();

var app = builder.Build();
var exportLimiter = new SemaphoreSlim(2, 2);
var monthRegex = new Regex(@"^\d{4}-(0[1-9]|1[0-2])$", RegexOptions.Compiled);

app.Use(async (ctx, next) =>
{
    ctx.Response.Headers["X-Content-Type-Options"] = "nosniff";
    ctx.Response.Headers["X-Frame-Options"] = "SAMEORIGIN";
    ctx.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    ctx.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    await next();
});

if (allowedOrigins.Length > 0)
    app.UseCors();

app.UseMiddleware<AuthMiddleware>();
app.UseStaticFiles();
app.MapRazorPages();
app.MapHub<TelemetryHub>("/telemetryHub");

static bool TryResolveReportDate(AppConfig c, string? rawDate, out DateOnly reportDate, out string error)
{
    var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, c.Timezone));
    if (string.IsNullOrWhiteSpace(rawDate))
    {
        reportDate = today;
        error = "";
        return true;
    }
    if (!DateOnly.TryParseExact(rawDate.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out reportDate))
    {
        error = "Format tanggal harus YYYY-MM-DD.";
        return false;
    }
    if (reportDate < new DateOnly(2020, 1, 1) || reportDate > today)
    {
        error = "Tanggal di luar rentang yang diizinkan.";
        return false;
    }
    error = "";
    return true;
}

app.MapGet("/api/status", (AppConfig c, ILogger<Program> log) =>
{
    var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, c.Timezone));
    object? overall = null;
    try
    {
        overall = AvailabilityReportService.BuildOverallPayload(c, today);
    }
    catch (Exception ex)
    {
        log.LogWarning(ex, "Gagal menyusun payload status overall.");
    }
    return Results.Json(new
    {
        status = "ok",
        overall,
        collector = DashboardUpdaterService.BuildCollectorStatus(c)
    });
});

app.MapGet("/export/availability.xlsx", async (AppConfig c, string? date, ILogger<Program> log, CancellationToken ct) =>
{
    if (!TryResolveReportDate(c, date, out var reportDate, out var err))
        return Results.BadRequest(err);

    if (!await exportLimiter.WaitAsync(TimeSpan.FromSeconds(15), ct))
        return Results.StatusCode(StatusCodes.Status429TooManyRequests);

    var dateStr = reportDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    try
    {
        var bytes = await Task.Run(() =>
        {
            var rep = AvailabilityReportService.BuildReport(c, reportDate);
            return AvailabilityReportService.BuildXlsxBytes(rep);
        }, ct);
        return Results.File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"network_availability_{dateStr}.xlsx");
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(ex.Message);
    }
    catch (Exception ex)
    {
        log.LogError(ex, "Gagal export XLSX harian untuk {Date}", dateStr);
        return Results.Problem("Gagal membuat file laporan XLSX.", statusCode: 500);
    }
    finally
    {
        exportLimiter.Release();
    }
});

app.MapGet("/export/availability.pdf", async (AppConfig c, string? date, ILogger<Program> log, CancellationToken ct) =>
{
    if (!TryResolveReportDate(c, date, out var reportDate, out var err))
        return Results.BadRequest(err);

    if (!await exportLimiter.WaitAsync(TimeSpan.FromSeconds(15), ct))
        return Results.StatusCode(StatusCodes.Status429TooManyRequests);

    var dateStr = reportDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    try
    {
        var bytes = await Task.Run(() =>
        {
            var rep = AvailabilityReportService.BuildReport(c, reportDate);
            return AvailabilityReportService.BuildPdfBytes(rep, c.RedAfterMinutes);
        }, ct);
        return Results.File(bytes, "application/pdf", $"network_availability_{dateStr}.pdf");
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(ex.Message);
    }
    catch (Exception ex)
    {
        log.LogError(ex, "Gagal export PDF harian untuk {Date}", dateStr);
        return Results.Problem("Gagal membuat file laporan PDF.", statusCode: 500);
    }
    finally
    {
        exportLimiter.Release();
    }
});

app.MapGet("/export/availability_monthly.xlsx", async (AppConfig c, string? month, ILogger<Program> log, CancellationToken ct) =>
{
    var defaultM = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, c.Timezone).ToString("yyyy-MM", CultureInfo.InvariantCulture);
    var m = string.IsNullOrWhiteSpace(month) ? defaultM : month.Trim();
    if (!monthRegex.IsMatch(m))
        return Results.BadRequest("Format bulan harus YYYY-MM.");

    if (!await exportLimiter.WaitAsync(TimeSpan.FromSeconds(15), ct))
        return Results.StatusCode(StatusCodes.Status429TooManyRequests);

    try
    {
        var bytes = await Task.Run(() => MonthlyReportService.BuildMonthlyXlsxBytes(c, m), ct);
        return Results.File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"availability_ONB_{m}.xlsx");
    }
    catch (InvalidOperationException ex)
    {
        return Results.BadRequest(ex.Message);
    }
    catch (Exception ex)
    {
        log.LogError(ex, "Gagal export XLSX bulanan untuk {Month}", m);
        return Results.Problem("Gagal membuat file laporan bulanan.", statusCode: 500);
    }
    finally
    {
        exportLimiter.Release();
    }
});

app.MapGet("/api/availability/hourly", (AppConfig c, string? date, ILogger<Program> log) =>
{
    if (!TryResolveReportDate(c, date, out var reportDate, out var err))
        return Results.BadRequest(new { error = err });

    try
    {
        var payload = DatabaseService.GetHourlyRdpAvailability(c, reportDate);
        return Results.Json(payload);
    }
    catch (Exception ex)
    {
        log.LogError(ex, "Gagal memuat data hourly untuk {Date}", reportDate);
        return Results.Problem("Gagal memuat tren availability per jam.", statusCode: 500);
    }
});

app.MapGet("/api/availability/cycle-payload", (HttpContext ctx, AppConfig c, ILogger<Program> log) =>
{
    if (!TryResolveReportDate(c, ctx.Request.Query["date"].ToString(), out var targetDate, out var err))
        return Results.BadRequest(new { ok = false, error = err });

    var inv = CultureInfo.InvariantCulture;
    var units = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
    long sumTotal = 0, sumAuto = 0, sumEdit = 0, sumGood = 0, sumBad = 0;
    int activeTrucks = 0;

    if (string.IsNullOrWhiteSpace(c.SqlConnectionString))
        return Results.Ok(new { ok = false, date = targetDate.ToString("yyyy-MM-dd", inv), units, overall = (object?)null });

    var excludedTruckNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    try
    {
        var excludedOids = DatabaseService.GetExcludedOidsForDate(c, targetDate);
        if (excludedOids.Count > 0)
        {
            var machineMap = MachineMapService.LoadMachineMapForReport(c);
            foreach (var oid in excludedOids)
            {
                if (machineMap.TryGetValue(oid, out var info) && !string.IsNullOrWhiteSpace(info.Name))
                    excludedTruckNames.Add(info.Name.Trim());
            }
        }
    }
    catch (Exception ex)
    {
        log.LogWarning(ex, "Gagal memuat daftar pengecualian unit untuk cycle-payload.");
    }

    var (breakStart, breakEnd) = DatabaseService.ResolveBreakWindow(c);
    string startWita = $"{targetDate.ToString("yyyy-MM-dd", inv)} 00:00:00";
    string endWita = $"{targetDate.AddDays(1).ToString("yyyy-MM-dd", inv)} 00:00:00";
    string breakStartSql = breakStart.ToString("HH:mm:ss", inv);
    string breakEndSql = breakEnd.ToString("HH:mm:ss", inv);

    const string sql = @"
SET NOCOUNT ON;
SET TRANSACTION ISOLATION LEVEL READ UNCOMMITTED;

DECLARE @start_wita      datetime2(0)   = CAST(? AS datetime2(0));
DECLARE @end_wita        datetime2(0)   = CAST(? AS datetime2(0));
DECLARE @break_start     time(0)        = CAST(? AS time(0));
DECLARE @break_end       time(0)        = CAST(? AS time(0));
DECLARE @start_utc       datetime2(0)   = DATEADD(HOUR, -8, @start_wita);
DECLARE @end_utc         datetime2(0)   = DATEADD(HOUR, -8, @end_wita);
DECLARE @MinPayload      decimal(18, 2) = 67000;
DECLARE @MinAvailability decimal(6, 2)  = 98.00;

WITH UnitCycleSummary AS (
    SELECT
        LTRIM(RTRIM(C.PRIMARYMACHINENAME)) AS TruckName,
        COUNT_BIG(*) AS TotalCycle,
        SUM(CASE WHEN C.CREATIONMODE IN (0, 1) THEN 1 ELSE 0 END) AS AutomaticCycle,
        SUM(CASE WHEN C.CREATIONMODE BETWEEN 2 AND 6 THEN 1 ELSE 0 END) AS EditCycle,
        SUM(CASE WHEN C.PAYLOAD >= @MinPayload THEN 1 ELSE 0 END) AS PayloadGood,
        SUM(CASE WHEN C.PAYLOAD < @MinPayload OR C.PAYLOAD IS NULL THEN 1 ELSE 0 END) AS PayloadBad
    FROM [mshist_rep].[dbo].[CYCLE] C WITH (NOLOCK)
    WHERE
        C.STARTTIME_UTC >= @start_utc
        AND C.STARTTIME_UTC < @end_utc
        AND (C.PRIMARYMACHINENAME LIKE 'CT%' OR C.PRIMARYMACHINENAME LIKE 'KT%')
        AND (
            CAST(DATEADD(HOUR, 8, C.STARTTIME_UTC) AS time(0)) < @break_start
            OR CAST(DATEADD(HOUR, 8, C.STARTTIME_UTC) AS time(0)) >= @break_end
        )
    GROUP BY LTRIM(RTRIM(C.PRIMARYMACHINENAME))
)
SELECT
    TruckName,
    TotalCycle,
    AutomaticCycle,
    EditCycle,
    CAST(AutomaticCycle * 100.0 / NULLIF(TotalCycle, 0) AS decimal(6, 2)) AS CycleAvailability,
    PayloadGood,
    PayloadBad,
    CAST(PayloadGood * 100.0 / NULLIF(TotalCycle, 0) AS decimal(6, 2)) AS PayloadAvailability,
    CASE
        WHEN AutomaticCycle * 100.0 / NULLIF(TotalCycle, 0) >= @MinAvailability
         AND PayloadGood * 100.0 / NULLIF(TotalCycle, 0) >= @MinAvailability
        THEN 'GOOD'
        ELSE 'BAD'
    END AS Summary
FROM UnitCycleSummary;";

    try
    {
        using var conn = new System.Data.Odbc.OdbcConnection(c.SqlConnectionString);
        conn.Open();
        using var cmd = new System.Data.Odbc.OdbcCommand(sql, conn) { CommandTimeout = 60 };
        cmd.Parameters.Add(new System.Data.Odbc.OdbcParameter { OdbcType = System.Data.Odbc.OdbcType.VarChar, Size = 32, Value = startWita });
        cmd.Parameters.Add(new System.Data.Odbc.OdbcParameter { OdbcType = System.Data.Odbc.OdbcType.VarChar, Size = 32, Value = endWita });
        cmd.Parameters.Add(new System.Data.Odbc.OdbcParameter { OdbcType = System.Data.Odbc.OdbcType.VarChar, Size = 16, Value = breakStartSql });
        cmd.Parameters.Add(new System.Data.Odbc.OdbcParameter { OdbcType = System.Data.Odbc.OdbcType.VarChar, Size = 16, Value = breakEndSql });

        using var rdr = cmd.ExecuteReader();
        while (rdr.Read())
        {
            if (rdr.IsDBNull(0)) continue;
            string truck = rdr.GetString(0).Trim();
            if (string.IsNullOrEmpty(truck) || excludedTruckNames.Contains(truck)) continue;

            long total = rdr.IsDBNull(1) ? 0L : Convert.ToInt64(rdr.GetValue(1), inv);
            long auto = rdr.IsDBNull(2) ? 0L : Convert.ToInt64(rdr.GetValue(2), inv);
            long edit = rdr.IsDBNull(3) ? 0L : Convert.ToInt64(rdr.GetValue(3), inv);
            double? cycPct = rdr.IsDBNull(4) ? null : Convert.ToDouble(rdr.GetValue(4), inv);
            long good = rdr.IsDBNull(5) ? 0L : Convert.ToInt64(rdr.GetValue(5), inv);
            long bad = rdr.IsDBNull(6) ? 0L : Convert.ToInt64(rdr.GetValue(6), inv);
            double? payPct = rdr.IsDBNull(7) ? null : Convert.ToDouble(rdr.GetValue(7), inv);
            string summary = rdr.IsDBNull(8) ? "BAD" : rdr.GetString(8);

            sumTotal += total;
            sumAuto += auto;
            sumEdit += edit;
            sumGood += good;
            sumBad += bad;
            if (total > 0) activeTrucks++;

            units[truck] = new
            {
                total_cycle = total,
                automatic_cycle = auto,
                edit_cycle = edit,
                cycle_availability_pct = cycPct,
                payload_good = good,
                payload_bad = bad,
                payload_availability_pct = payPct,
                summary
            };
        }

        double? overallCycle = sumTotal > 0 ? Math.Round(sumAuto * 100.0 / sumTotal, 2) : null;
        double? overallPayload = sumTotal > 0 ? Math.Round(sumGood * 100.0 / sumTotal, 2) : null;

        return Results.Ok(new
        {
            ok = true,
            date = targetDate.ToString("yyyy-MM-dd", inv),
            min_payload = 67000,
            min_availability = 98.00,
            overall = new
            {
                total_cycle = sumTotal,
                automatic_cycle = sumAuto,
                edit_cycle = sumEdit,
                cycle_availability_pct = overallCycle,
                payload_good = sumGood,
                payload_bad = sumBad,
                payload_availability_pct = overallPayload,
                unit_count = activeTrucks
            },
            units
        });
    }
    catch (Exception ex)
    {
        log.LogError(ex, "Query cycle-payload gagal untuk {Date}", targetDate);
        return Results.Ok(new { ok = false, error = "Data cycle dan payload sementara tidak tersedia.", units, overall = (object?)null });
    }
});

app.Run();