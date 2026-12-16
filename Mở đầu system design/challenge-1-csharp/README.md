# Thử thách 1: Dựng cụm Status Service cân bằng tải (C# / ASP.NET Core + Nginx)

## 1. Mục tiêu & Kiến trúc
Xây dựng một dịch vụ web **stateless** bằng C# (.NET 8 ASP.NET Core) đặt sau **Nginx Load Balancer**, chạy bằng Docker Compose với **3 replica**, nhằm chứng minh:
- Khả năng phân tải **round-robin** qua trường `servedBy` (Container ID).
- Khả năng chịu tải CPU-bound qua `/api/heavy`.
- Sự khác biệt giữa **per-instance metrics** (`/api/metrics`) và **aggregate metrics** ở production.

```text
Client ──(HTTP :8080)──▶ Nginx LB ──(round-robin :3000)──┬──▶ status-service-1 (5163b6221089)
                                                         ├──▶ status-service-2 (e2186bcf6602)
                                                         └──▶ status-service-3 (33da9ac56517)
```

## 2. Cấu trúc thư mục
- `status-service/Program.cs`: Khởi tạo ASP.NET Core Web API, lắng nghe trên `PORT` (mặc định `3000`).
- `status-service/StatusController.cs`: Định nghĩa 3 endpoint `/api/status`, `/api/heavy`, `/api/metrics`.
- `status-service/Dockerfile`: Multi-stage build (.NET 8 SDK → ASP.NET 8 Alpine).
- `.docker/nginx.conf`: Cấu hình Nginx `resolver 127.0.0.11 valid=1s;` + `set $backend` để tự động cập nhật IP các replica từ Docker DNS.
- `.docker/compose.yaml`: Định nghĩa 2 service `nginx` (mở port `8080:80`) và `status-service` (chỉ `expose: 3000` nội bộ).

## 3. Thiết kế Stateless & Thread-safe trong C#
- **Stateless:** Mỗi container không lưu state phiên của user trong RAM, nên Nginx có thể đẩy bất kỳ request nào tới bất kỳ replica nào.
- **Thread-safe:** ASP.NET Core xử lý request đồng thời trên Thread Pool đa luồng, vì vậy bộ đếm `_requestCount` dùng `Interlocked.Increment(ref _requestCount)` thay cho `_requestCount++` để tránh race condition (lost update).
- **Đo RAM không ép GC:** `GC.GetTotalMemory(forceFullCollection: false)` đo dung lượng managed heap thực tế mà không gây GC pause nhân tạo.

## 4. Hướng dẫn khởi chạy
```powershell
cd .docker
docker compose up -d --build --scale status-service=3
```
Dọn dẹp sau khi kiểm thử:
```powershell
docker compose down -v
```

## 5. Bằng chứng kiểm thử thực tế (3 replica)
### Phân tải trên `/api/status` (9 request)
```text
1: servedBy=5163b6221089 status=ok
2: servedBy=e2186bcf6602 status=ok
3: servedBy=33da9ac56517 status=ok
4: servedBy=5163b6221089 status=ok
5: servedBy=5163b6221089 status=ok
6: servedBy=e2186bcf6602 status=ok
7: servedBy=e2186bcf6602 status=ok
8: servedBy=33da9ac56517 status=ok
9: servedBy=33da9ac56517 status=ok
```
Cả 3 container ID (`5163b6221089`, `e2186bcf6602`, `33da9ac56517`) đều nhận traffic đều qua Nginx.

### Metrics độc lập trên `/api/metrics` (6 request)
```text
1: servedBy=33da9ac56517 requestCount=4 mem=2.08MB
2: servedBy=e2186bcf6602 requestCount=4 mem=2.08MB
3: servedBy=5163b6221089 requestCount=4 mem=2.11MB
4: servedBy=5163b6221089 requestCount=5 mem=2.18MB
5: servedBy=e2186bcf6602 requestCount=5 mem=2.14MB
6: servedBy=e2186bcf6602 requestCount=6 mem=2.16MB
```
Mỗi node giữ bộ đếm `requestCount` và mức RAM riêng trong vùng nhớ process của chính nó.

## 6. Bài học rút ra
- **Scale ngang cần Stateless:** Nếu lưu session/giỏ hàng trong RAM cục bộ, request chuyển sang node khác sẽ mất dữ liệu; state dùng chung phải đẩy ra Redis/Database.
- **Per-instance vs Aggregate Metrics:** Endpoint `/api/metrics` chỉ phản ánh sức khoẻ của 1 node đơn lẻ; trong production cần gom số liệu từ toàn bộ cụm (OpenTelemetry / Prometheus) để nhìn được tổng RPS và P95/P99 latency toàn hệ thống.
