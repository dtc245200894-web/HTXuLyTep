# Tuần 1 - Phân tích yêu cầu và thiết kế

## 1. Mục tiêu

Thống nhất phạm vi phiên bản đầu tiên, luồng xử lý bất đồng bộ, API, dữ liệu và
các quyết định kiến trúc để làm cơ sở triển khai trong những tuần tiếp theo.

## 2. Yêu cầu chức năng

1. Người dùng tải tệp lên; hệ thống lưu tệp gốc và trả về `fileId`.
2. Người dùng tạo job bằng `fileId`, loại xử lý và các tùy chọn cần thiết.
3. API lưu job ở trạng thái `Pending`, sau đó gửi message chứa định danh job vào
   RabbitMQ và trả về `jobId`.
4. Worker nhận message, chuyển job sang `Processing`, thực hiện xử lý, lưu kết
   quả và cập nhật `Completed`; nếu không xử lý được thì cập nhật `Failed`.
5. Người dùng xem chi tiết hoặc danh sách job.
6. Người dùng tải kết quả nếu job đã `Completed`.

## 3. Luồng chính

```text
Client -- upload --> File API -- lưu tệp gốc --> File Storage
                         |
                         +-- lưu metadata --> SQLite

Client -- tạo job --> File API -- lưu Pending --> SQLite
                         |
                         +-- message(jobId) --> RabbitMQ --> Worker
                                                        |       |
                                                        |       +-- đọc tệp gốc
                                                        |       +-- xử lý và lưu kết quả
                                                        +-- cập nhật trạng thái --> SQLite

Client -- tra cứu/tải kết quả --> File API --> SQLite / File Storage
```

Message chỉ chứa định danh và thông tin cần để tìm job; không đưa nội dung tệp
vào RabbitMQ. API phản hồi sau khi ghi nhận yêu cầu, không chờ Worker hoàn tất.

## 4. API phiên bản đầu

| Phương thức | Endpoint | Mục đích |
|---|---|---|
| `POST` | `/files` | Tải tệp lên; nhận `multipart/form-data`, trả `fileId` |
| `POST` | `/jobs` | Tạo job từ `fileId`, `operation` và `options`; trả `202 Accepted` cùng `jobId` |
| `GET` | `/jobs/{id}` | Xem trạng thái và thông tin kết quả của một job |
| `GET` | `/jobs` | Liệt kê job, dự kiến có phân trang |
| `GET` | `/files/{id}/result` | Tải kết quả; chỉ khả dụng khi job hoàn tất |

### Dữ liệu tạo job dự kiến

```json
{
  "fileId": "file-id",
  "operation": "thumbnail",
  "options": {
    "width": 320,
    "height": 320
  }
}
```

Tuần 4 hỗ trợ operation `thumbnail`; nếu không truyền options, kích thước mặc
định là 320x320. Message RabbitMQ chỉ chứa `jobId`, còn trạng thái ban đầu được
lưu là `Pending`. API trả `503` và lưu job ở trạng thái `Failed` nếu message
không thể được publish. Worker tạo ảnh JPEG trong storage kết quả, giữ nguyên
tỷ lệ trong giới hạn width/height, rồi cập nhật trạng thái `Completed`.
Các endpoint tra cứu/tải kết quả sẽ được triển khai sau.

## 5. Mô hình dữ liệu ban đầu

### File

- `Id`: định danh tệp.
- `OriginalName`: tên tệp người dùng tải lên.
- `StoragePath`: vị trí lưu nội dung tệp gốc.
- `ContentType`, `SizeBytes`: metadata phục vụ kiểm tra và tải tệp.
- `CreatedAt`: thời điểm tải lên.

### Job

- `Id`, `FileId`: định danh job và tệp đầu vào.
- `Operation`, `Options`: loại xử lý và cấu hình.
- `Status`: `Pending`, `Processing`, `Completed` hoặc `Failed`.
- `ResultPath`: vị trí kết quả sau khi hoàn tất, có thể chưa có.
- `ErrorMessage`: thông tin lỗi phù hợp để chẩn đoán, có thể chưa có.
- `CreatedAt`, `StartedAt`, `CompletedAt`: mốc thời gian của job.

Một tệp có thể được dùng cho nhiều job. Job giữ tham chiếu tới tệp gốc; kết quả
được lưu riêng để không ghi đè nội dung ban đầu.

## 6. Quy tắc trạng thái

```text
Pending -> Processing -> Completed
                       -> Failed
```

Ở phiên bản đầu, `Completed` và `Failed` là trạng thái kết thúc. Job lỗi không
được báo thành công; chính sách thử lại sẽ được quyết định trong tuần 8.
Worker cần xử lý message lặp an toàn để hạn chế tạo kết quả trùng.

## 7. Quyết định và giả định ban đầu

- Công nghệ API/Worker: .NET / ASP.NET Core (theo lựa chọn hiện tại).
- Cơ sở dữ liệu ban đầu đề xuất PostgreSQL; tuần 2 chốt SQLite để chạy local
  không cần cài database server. Hàng đợi bắt buộc theo đề bài là RabbitMQ.
- Storage ban đầu là thư mục `data/files` cục bộ trong repository (được Git
  bỏ qua); có thể cân nhắc object storage nếu yêu cầu triển khai cần nhiều máy.
- Thao tác đầu tiên: tạo thumbnail; cần chọn thư viện xử lý ảnh phù hợp và xác
  nhận định dạng hỗ trợ trước khi triển khai.
- Cần giới hạn dung lượng, kiểm tra đầu vào và không tin đường dẫn/tên tệp do
  client gửi. Ngưỡng cụ thể sẽ được cấu hình khi triển khai upload.

## 8. Tiêu chí hoàn thành tuần 1

- Phạm vi phiên bản đầu và luồng API/Worker được mô tả.
- Các endpoint, trạng thái job và dữ liệu chính đã có bản thiết kế ban đầu.
- Có lộ trình 8 tuần để chia nhỏ sản phẩm thành các mốc có thể kiểm tra.
