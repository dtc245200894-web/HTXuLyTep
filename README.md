# Hệ thống xử lý tệp bất đồng bộ

Đồ án xây dựng API nhận yêu cầu xử lý tệp, đẩy công việc vào RabbitMQ và để
Worker xử lý ở chế độ nền. Người dùng có thể theo dõi trạng thái và tải kết quả.

## Công nghệ dự kiến

- .NET 11 / ASP.NET Core cho API và Worker.
- SQLite lưu thông tin tệp, job và kết quả.
- RabbitMQ làm hàng đợi xử lý.
- File storage local lưu tệp gốc và kết quả; không cần Docker.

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
- `src/FileProcessing.Infrastructure`: cấu hình SQLite, RabbitMQ và thư mục file storage.
- `tests/FileProcessing.UnitTests`: kiểm thử đơn vị.
- `tests/FileProcessing.IntegrationTests`: kiểm thử tích hợp.
- `infrastructure`: cấu hình dịch vụ phát triển sẽ được bổ sung sau.

## Chạy khung chương trình

Yêu cầu: cài .NET 11 SDK và cài/chạy RabbitMQ Server local trên cổng `5672`
(RabbitMQ cần Erlang/OTP). Không cần cài SQLite server.
Database SQLite và file storage được lưu trong thư mục `data/` ở gốc repository
(cùng một vị trí cho API và Worker). Thư mục này đã được thêm vào `.gitignore`
để database và tệp runtime không bị commit/push. Có thể đổi vị trí bằng biến môi
trường `FileProcessing__DataDirectory` (đường dẫn tương đối tính từ thư mục
project đang chạy, hoặc dùng đường dẫn tuyệt đối).

RabbitMQ mặc định dùng tài khoản local `guest`/`guest`. Có thể cấu hình lại bằng
các biến môi trường `RabbitMq__HostName`, `RabbitMq__Port`, `RabbitMq__UserName`,
`RabbitMq__Password` và `RabbitMq__VirtualHost`; không lưu mật khẩu thật trong Git.

```powershell
dotnet restore
dotnet build
dotnet run --project src\FileProcessing.Api
```

Sau khi API chạy, `GET /health` kiểm tra API còn hoạt động và
`GET /health/dependencies` kiểm tra SQLite, file storage và RabbitMQ.
Worker kết nối SQLite và RabbitMQ khi khởi động, có thể chạy riêng bằng:

```powershell
dotnet run --project src\FileProcessing.Worker
```

Khung giao diện Blazor có thể chạy riêng bằng:

```powershell
dotnet run --project src\FileProcessing.Web
```

Các luồng tải tệp, tạo job và tiêu thụ message vẫn chưa được triển khai.

## Tuần 1

Đầu ra phân tích và thiết kế được ghi tại
[`docs/week-1-design.md`](docs/week-1-design.md). Nền tảng local SQLite,
RabbitMQ và file storage được cấu hình trong tuần 2.
