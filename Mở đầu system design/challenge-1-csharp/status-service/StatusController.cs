using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;

namespace StatusService;

[ApiController]
[Route("api")]
public class StatusController : ControllerBase
{
    // Bộ đếm request riêng của từng container (per-instance).
    // ASP.NET Core xử lý request đa luồng trên ThreadPool nên phải dùng Interlocked.Increment để tránh race condition.
    private static int _requestCount;
    private static readonly DateTime _startTime = DateTime.UtcNow;

    [HttpGet("status")]
    public IActionResult GetStatus()
    {
        Interlocked.Increment(ref _requestCount);
        return Ok(new
        {
            status = "ok",
            servedBy = Environment.MachineName,
            timestamp = DateTime.UtcNow.ToString("o")
        });
    }

    [HttpGet("heavy")]
    public IActionResult RunHeavy([FromQuery] long load = 1_000_000)
    {
        if (load <= 0)
        {
            load = 1_000_000;
        }

        var sw = Stopwatch.StartNew();
        double result = 0;
        for (long i = 0; i < load; i++)
        {
            result += Math.Sqrt(i) * Math.Atan(i);
        }
        sw.Stop();
        _ = result; // Giữ biến result để JIT không tối ưu bỏ vòng lặp

        Interlocked.Increment(ref _requestCount);
        return Ok(new
        {
            servedBy = Environment.MachineName,
            duration = $"{sw.ElapsedMilliseconds}ms",
            iterations = load,
            result = "completed"
        });
    }

    [HttpGet("metrics")]
    public IActionResult GetMetrics()
    {
        Interlocked.Increment(ref _requestCount);
        // false = không ép Garbage Collector chạy trước khi đo -> phản ánh áp lực RAM thực tế
        var usedBytes = GC.GetTotalMemory(forceFullCollection: false);
        var memoryUsageMB = Math.Round(usedBytes / 1024.0 / 1024.0, 2);
        var uptimeSeconds = (long)(DateTime.UtcNow - _startTime).TotalSeconds;

        return Ok(new
        {
            servedBy = Environment.MachineName,
            requestCount = _requestCount,
            uptimeSeconds,
            memoryUsageMB,
            timestamp = DateTime.UtcNow.ToString("o")
        });
    }
}
