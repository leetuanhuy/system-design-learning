var builder = WebApplication.CreateBuilder(args);

// Đăng ký Controller theo pattern [ApiController]
builder.Services.AddControllers();

// Đọc PORT từ biến môi trường (mặc định 3000 để khớp với Nginx upstream)
var port = Environment.GetEnvironmentVariable("PORT") ?? "3000";
builder.WebHost.UseUrls($"http://+:{port}");

var app = builder.Build();
app.MapControllers();
app.Run();
