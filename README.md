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
- Tạo thumbnail JPEG cho ảnh PNG/JPEG/WebP.
- Chuyển DOCX sang PDF.
- Nén DOCX thành tệp GZip (`.docx.gz`).

## Lộ trình dự kiến (8 tuần)

1. Phân tích yêu cầu, thiết kế kiến trúc, API và dữ liệu.
2. Tạo solution .NET, cấu hình môi trường phát triển và dịch vụ phụ trợ.
3. Xây dựng API tải tệp và lưu metadata.
4. Tạo job, lưu trạng thái và gửi message vào RabbitMQ.
5. Hoàn thiện Worker nhận job, xử lý tệp và cập nhật trạng thái; bắt đầu giao
   diện upload/tạo job.
6. Hoàn thiện API tra cứu job, danh sách job và tải kết quả; kết nối với giao
   diện.
7. Hoàn thiện giao diện, tài liệu, hướng dẫn chạy và chuẩn bị demo.
8. Kiểm thử end-to-end, kiểm tra lỗi/retry, sửa lỗi và chốt sản phẩm.

## Cấu trúc solution

- `src/FileProcessing.Api`: Web API kiểm tra `/health`, tải tệp qua `POST /files`,
  tra cứu metadata qua `GET /files/{id}`, tạo job qua `POST /jobs`, liệt kê/tra
  cứu qua `GET /jobs` và `GET /jobs/{id}`, tải kết quả qua
  `GET /jobs/{id}/result` hoặc `GET /files/{id}/result`.
- `src/FileProcessing.Web`: giao diện Blazor để upload ảnh/DOCX, tạo job, theo
  dõi trạng thái và tải kết quả.
- `src/FileProcessing.Worker`: consumer RabbitMQ, tạo thumbnail và xử lý tệp
  DOCX, cập nhật trạng thái job.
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

Chạy một lần sau khi clone repository (hoặc khi có thay đổi package):

```powershell
dotnet restore
dotnet build
```

Mở **3 terminal** tại thư mục gốc repository, rồi chạy mỗi lệnh trong terminal
riêng:

```powershell
dotnet run --project src\FileProcessing.Api
```

```powershell
dotnet run --project src\FileProcessing.Worker
```

```powershell
dotnet run --project src\FileProcessing.Web
```

Mở giao diện tại `http://localhost:5082/`. API chạy tại `http://localhost:5286/`.

Chức năng chuyển DOCX sang PDF cần LibreOffice được cài trên máy chạy Worker.
Tải bộ cài Windows từ [trang chính thức LibreOffice](https://www.libreoffice.org/download/download-libreoffice/).
Mặc định Worker tìm lệnh `soffice` trong `PATH`. Nếu không có trong `PATH`, hãy
đặt biến môi trường `FileProcessing__LibreOfficePath` thành đường dẫn đầy đủ
đến `soffice.exe` trong terminal Worker, ví dụ:

```powershell
$env:FileProcessing__LibreOfficePath = "C:\Program Files\LibreOffice\program\soffice.exe"
```

Sau đó khởi động Worker trong cùng terminal. Nếu LibreOffice chưa cài hoặc
không tìm thấy, job chuyển đổi sẽ chuyển sang `Failed` với hướng dẫn cấu hình.

Database tự áp dụng EF Core migrations khi API khởi động lần đầu. File SQLite
local không được commit; migration tạo schema được lưu trong repository.

Trong giao diện, chọn thao tác và tệp phù hợp rồi nhấn **Tải lên và xử lý**.
Thumbnail yêu cầu PNG/JPEG/WebP; hai thao tác Word yêu cầu DOCX. Kết quả được
lưu trong `data/files/results`. Nén DOCX hiện dùng GZip, vì vậy kết quả có đuôi
`.docx.gz` và cần giải nén trước khi mở trong Word; do DOCX vốn đã là ZIP nên
nén thêm có thể không giảm kích thước. API health check: `/health` và
`/health/dependencies`.

SkiaSharp dùng native assets Win32 cho môi trường Windows hiện tại.

## Kịch bản demo

1. Khởi động RabbitMQ, API, Worker và giao diện theo hướng dẫn ở trên.
2. Trên giao diện, chọn **Tạo thumbnail ảnh**, tải một ảnh PNG/JPG/WebP lên và
   gửi job. Chờ trạng thái `Completed`, rồi nhấn **Tải kết quả** để tải JPEG.
3. Chọn **Nén Word (.docx) thành .gz**, tải DOCX lên, gửi job và tải `.docx.gz`.
   Giải nén để lấy DOCX gốc.
4. Nếu Worker đã cài LibreOffice, chọn **Chuyển Word (.docx) sang PDF**, gửi
   DOCX và tải PDF khi job hoàn tất.
5. Mở lịch sử job để trình bày trạng thái, thời gian, thông báo lỗi và các kết
   quả của từng yêu cầu.

## Tiến độ hiện tại

Tuần 1 hoàn thiện phân tích và khung solution tại [`docs/week-1-design.md`](docs/week-1-design.md).
Tuần 2 cấu hình SQLite/RabbitMQ local; tuần 3 thêm migration và API upload tệp.
Tuần 4 thêm API tạo job, lưu trạng thái `Pending` vào SQLite và publish message
định danh job vào RabbitMQ. Nếu RabbitMQ không nhận được message, job được đánh
dấu `Failed` và API trả `503 Service Unavailable`.
Tuần 5 thêm consumer RabbitMQ để tạo thumbnail JPEG, cập nhật trạng thái job,
cùng giao diện Blazor upload ảnh và tạo job. Tuần 6 thêm tra cứu/phân trang job,
tải kết quả, cập nhật giao diện theo dõi trạng thái và hỗ trợ nén DOCX.
Tuần 7 bổ sung chuyển DOCX sang PDF thông qua LibreOffice trên máy Worker,
cùng hướng dẫn thao tác và kịch bản demo. Tuần 8 hoàn thiện giao diện đáp ứng
màn hình điện thoại/máy tính, làm rõ quy trình, trạng thái job và thông báo theo
từng thao tác; kiểm tra luồng DOCX sang PDF qua API, RabbitMQ, Worker và tải kết quả.
