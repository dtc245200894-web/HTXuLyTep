# Hệ thống xử lý tệp bất đồng bộ

Đồ án xây dựng API nhận yêu cầu xử lý tệp, đẩy công việc vào RabbitMQ và để
Worker xử lý ở chế độ nền. Người dùng có thể theo dõi trạng thái và tải kết quả.

## Công nghệ dự kiến

- .NET 11 / ASP.NET Core cho API và Worker.
- PostgreSQL lưu thông tin tệp, job và kết quả.
- RabbitMQ làm hàng đợi xử lý.
- Docker Compose để chạy các dịch vụ phụ trợ trong môi trường phát triển.

Đây là lựa chọn khởi đầu vì đề bài chưa quy định cơ sở dữ liệu hay cách triển
khai. Có thể điều chỉnh nếu môn học có yêu cầu khác.

## Phạm vi chức năng

- Tải tệp lên và đăng ký job xử lý.
- Xử lý bất đồng bộ bằng Worker, không giữ request HTTP trong lúc chờ xử lý.
- Theo dõi các trạng thái `Pending`, `Processing`, `Completed`, `Failed`.
- Liệt kê/tra cứu job và tải kết quả khi xử lý thành công.
- Thao tác xử lý đầu tiên dự kiến: tạo thumbnail; các thao tác khác được bổ sung
  sau khi luồng cơ bản hoạt động.

## Lộ trình dự kiến (8 tuần)

1. Phân tích yêu cầu, thiết kế kiến trúc, API và dữ liệu.
2. Tạo solution .NET, cấu hình môi trường phát triển và dịch vụ phụ trợ.
3. Xây dựng API tải tệp và lưu metadata.
4. Tạo job, lưu trạng thái và gửi message vào RabbitMQ.
5. Xây dựng Worker xử lý tệp và cập nhật trạng thái.
6. Hoàn thiện API tra cứu job, danh sách job và tải kết quả.
7. Kiểm thử luồng tích hợp, lỗi, retry và hoàn thiện validation.
8. Hoàn thiện tài liệu, hướng dẫn chạy, demo và rà soát sản phẩm.

## Cấu trúc solution

- `src/FileProcessing.Api`: Web API, hiện có endpoint kiểm tra `/health`.
- `src/FileProcessing.Web`: khung giao diện Blazor, chưa có chức năng nghiệp vụ.
- `src/FileProcessing.Worker`: tiến trình nền, sẵn sàng để bổ sung consumer.
- `src/FileProcessing.Application`: use case và điều phối nghiệp vụ.
- `src/FileProcessing.Domain`: mô hình và quy tắc nghiệp vụ.
- `src/FileProcessing.Infrastructure`: tích hợp database, message broker và storage.
- `tests/FileProcessing.UnitTests`: kiểm thử đơn vị.
- `tests/FileProcessing.IntegrationTests`: kiểm thử tích hợp.
- `infrastructure`: cấu hình dịch vụ phát triển sẽ được bổ sung sau.

## Chạy khung chương trình

```powershell
dotnet restore
dotnet build
dotnet run --project src\FileProcessing.Api
```

Sau khi API chạy, kiểm tra `GET /health`. Worker có thể chạy riêng bằng:

```powershell
dotnet run --project src\FileProcessing.Worker
```

Khung giao diện Blazor có thể chạy riêng bằng:

```powershell
dotnet run --project src\FileProcessing.Web
```

Các luồng tải tệp, tạo job, PostgreSQL và RabbitMQ chưa được triển khai.

## Tuần 1

Đầu ra phân tích và thiết kế được ghi tại
[`docs/week-1-design.md`](docs/week-1-design.md). Solution .NET ban đầu đã được
tạo để làm nền cho các tuần triển khai tiếp theo.
