# Hệ thống xử lý tệp bất đồng bộ

Đồ án xây dựng API nhận yêu cầu xử lý tệp, đẩy công việc vào RabbitMQ và để
Worker xử lý ở chế độ nền. Người dùng có thể theo dõi trạng thái và tải kết quả.

## Công nghệ dự kiến

- .NET / ASP.NET Core cho API và Worker.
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

## Tuần 1

Đầu ra tuần này là tài liệu yêu cầu và thiết kế ban đầu tại
[`docs/week-1-design.md`](docs/week-1-design.md). Chưa có mã nguồn ứng dụng.
