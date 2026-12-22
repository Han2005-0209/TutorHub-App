# 04 — HỢP ĐỒNG API HIỆN TẠI & ĐỀ XUẤT REST API CHO .NET 10 (API CONTRACT)

- **Nguồn:** Thiết kế chuẩn `docs/diagrams/03-class-v4.drawio:1-1015` (24 lớp, 18 enum, phương thức lớp/đối tượng) và `docs/diagrams/01-use-case.drawio:1-440` (47 Use Case); đối chiếu tham khảo toàn bộ 120 endpoints của code cũ tại `backend/src/app.ts:56-82`, `backend/src/modules/**/*.routes.ts`, `backend/src/config/constants.ts:1-93`.
- **Độ tin cậy:** Cao (100% endpoint hiện có lấy từ các tệp `*.routes.ts` và `app.ts`; endpoint đề xuất cho .NET 10 bám sát 2 sơ đồ chuẩn `03-class-v4.drawio` + `01-use-case.drawio`).
- **Việc cần người xác nhận:**
  1. Xác nhận tiền tố đường dẫn REST cho .NET 10 là `/api/...` (khớp với `GET /api/health` trong yêu cầu PHA 2) và đổi `/api/v1/dat-lich` → `/api/don-dat-lich`, `/api/v1/yeu-thich` → `/api/muc-yeu-thich` theo đúng tên lớp v4.
  2. Xác nhận toàn bộ JSON request/response của stack .NET 10 dùng **`camelCase`** (`duLieu`, `meta`, `loi`, `thongBao`, `maDon`, `giaSuMonHocId`, ...) theo đúng quy ước đích ở Mục 10, thay cho `snake_case` của stack cũ.

---

## 1. Quy ước chung của REST API đích (.NET 10 Web API)

1. **Định dạng JSON (`camelCase`) & Envelope thống nhất**:
   - Thành công đơn lẻ:
     ```json
     { "duLieu": { "id": "...", "maDon": "BK-20261119-A1B2" } }
     ```
   - Thành công có phân trang (`meta.tongTrang = 0` khi `tong = 0`, khắc phục sự bất nhất của code cũ):
     ```json
     {
       "duLieu": [ ... ],
       "meta": { "trang": 1, "kichThuocTrang": 12, "tong": 45, "tongTrang": 4 }
     }
     ```
   - Lỗi (`4xx` / `5xx`):
     ```json
     {
       "loi": {
         "ma": "KHUNG_GIO_DA_DAT",
         "thongBao": "Khung giờ vừa có người đặt, vui lòng chọn giờ khác.",
         "chiTiet": [{ "truong": "batDauLuc", "thongBao": "Trùng lịch" }],
         "maYeuCau": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01"
       }
     }
     ```
2. **Xác thực & Phân quyền**:
   - Dùng duy nhất header `Authorization: Bearer <accessToken>` (**KHÔNG dùng cookie** vì frontend trên Vercel khác domain với API).
   - 3 vai trò chuẩn theo `enum VaiTro` của `03-class-v4.drawio:320`: `HOC_SINH`, `GIA_SU`, `QUAN_TRI`.
3. **Tham số phân trang chuẩn**: `?trang=1&kichThuocTrang=12&sapXep=-taoLuc` (`kichThuocTrang` trong khoảng `1..50`).

---

## 2. Bảng ánh xạ toàn bộ Endpoints hiện có (120 routes cũ) → Đề xuất REST .NET 10 (theo 47 Use Case & Class v4)

> **Ghi chú**: Code cũ có 120 route do tách lẻ nhiều alias/sub-route và bảng thừa (`cap-lop`, `khu-vuc`, `PATCH` trùng `POST` ở quản trị). Ở cột **Đề xuất .NET 10 [ĐỀ XUẤT]**, các endpoint được tinh gọn, chuẩn hóa theo 24 lớp của `03-class-v4.drawio` và 47 Use Case của `01-use-case.drawio`.

### 2.1. Hệ thống & Danh mục công khai (`UC_TrangChu`, `MonHoc`)

| # | Endpoint cũ (`backend/src/...`) | Vai trò cũ | Request / Response cũ (`snake_case`) | Mã lỗi cũ | Đề xuất REST .NET 10 (`camelCase`) [ĐỀ XUẤT] |
| :-: | :--- | :--- | :--- | :--- | :--- |
| 1 | `GET /api/v1/health` (`app.ts:56`) | Công khai | Res `200`: `{ du_lieu: { trang_thai, csdl, thoi_gian_chay } }` | — | **`GET /api/health`** (Bắt buộc ở PHA 2) → `{ duLieu: { trangThai: "ok", thoiGianUtc: "..." } }` |
| 2 | `GET /api/v1/chinh-sach-dat-lich` (`mon_hoc.routes.ts:17`) | Công khai | Res `200`: `{ du_lieu: CauHinhDatLichHeThong }` | — | **`GET /api/cau-hinh/chinh-sach-dat-lich`** |
| 3 | `GET /api/v1/mon-hoc` (`mon_hoc.routes.ts:25`) | Công khai | Res `200`: `{ du_lieu: MonHoc[] }` (`dang_hoat_dong=true`) | — | **`GET /api/mon-hoc`** (`MonHoc.layDsMonHoc()`) |
| 4 | `GET /api/v1/cap-lop` (`mon_hoc.routes.ts:36`) | Công khai | Res `200`: `{ du_lieu: CapLop[] }` | — | *(Gộp vào enum `CapLop` gồm 5 giá trị `TIEU_HOC, THCS, THPT, DAI_HOC, LUYEN_THI` theo `03-class-v4.drawio:338`)* |
| 5 | `GET /api/v1/khu-vuc` (`mon_hoc.routes.ts:46`) | Công khai | Query `cap?, khu_vuc_cha_id?` → `KhuVuc[]` | `400` | *(Theo `03-class-v4.drawio:85`, `NguoiDung.khuVuc` là `String [0..1]`; không cần bảng `KhuVuc`)* |

### 2.2. Xác thực & Hồ sơ tài khoản (`UC_DangKy`, `UC_DangNhapXuat`, `UC_QuanLyHoSo`, `NguoiDung`)

| # | Endpoint cũ (`xac_thuc.routes.ts`, `nguoi_dung.routes.ts`) | Vai trò cũ | Request / Response cũ | Mã lỗi cũ | Đề xuất REST .NET 10 (`camelCase`, JWT Bearer thuần) [ĐỀ XUẤT] |
| :-: | :--- | :--- | :--- | :--- | :--- |
| 6 | `POST /api/v1/xac-thuc/dang-ky` (`L17`) | Công khai | Body: `{ email, mat_khau, ho_ten, vai_tro('NGUOI_DUNG'\|'GIA_SU'), so_dien_thoai? }` → `201` | `400 MAT_KHAU_YEU`, `409 EMAIL_DA_DUOC_DUNG`, `429` | **`POST /api/xac-thuc/dang-ky`** (`NguoiDung.dangKy`, `vaiTro: "HOC_SINH" \| "GIA_SU"`) |
| 7 | `POST /api/v1/xac-thuc/dang-nhap` (`L24`) | Công khai | Body: `{ email, mat_khau }` → `200 { access_token, nguoi_dung }` + cookie `refresh_token` | `401 SAI_THONG_TIN_DANG_NHAP`, `403 TAI_KHOAN_BI_KHOA`, `423 TAI_KHOAN_TAM_KHOA` | **`POST /api/xac-thuc/dang-nhap`** (`NguoiDung.dangNhap`) → trả `{ accessToken, refreshToken, hetHanLuc, nguoiDung }` trong JSON body (**bỏ cookie**) |
| 8 | `POST /api/v1/xac-thuc/lam-moi` (`L31`) | Công khai (cookie) | Đọc cookie `refresh_token` → `200 { access_token, nguoi_dung }` | `401 CHUA_DANG_NHAP`, `401 TOKEN_KHONG_HOP_LE` | **`POST /api/xac-thuc/lam-moi`** — nhận `{ refreshToken }` qua JSON body (**không dùng cookie**) |
| 9 | `POST /api/v1/xac-thuc/dang-xuat` (`L33`) | Đã đăng nhập | Thu hồi refresh token → `200` | `401` | **`POST /api/xac-thuc/dang-xuat`** (`NguoiDung.dangXuat`) |
| 10 | `GET /api/v1/xac-thuc/toi` (`L39`) | Đã đăng nhập | Res `200`: `{ du_lieu: ThongTinNguoiDungCongKhai }` | `401`, `404` | **`GET /api/nguoi-dung/toi`** |
| 11 | `POST /api/v1/xac-thuc/xac-thuc-email` (`L45`) | Công khai | Body: `{ token }` → `200` | `400 TOKEN_KHONG_HOP_LE` | **`POST /api/xac-thuc/xac-thuc-email`** |
| 12 | `POST /api/v1/xac-thuc/gui-lai-xac-thuc` (`L52`) | Đã đăng nhập | Res `200`: `{ du_lieu: { da_gui: true } }` | `401`, `429` | **`POST /api/xac-thuc/gui-lai-xac-thuc`** |
| 13 | `POST /api/v1/xac-thuc/quen-mat-khau` (`L59`) | Công khai | Body: `{ email }` → `200` | `400`, `403` (bị khóa), `404` (`KHONG_TIM_THAY_TAI_KHOAN`), `429`, `503` | **`POST /api/xac-thuc/quen-mat-khau`** |
| 14 | `POST /api/v1/xac-thuc/dat-lai-mat-khau` (`L66`) | Công khai | Body: `{ token, matKhauMoi }` → `200` | `400 MAT_KHAU_YEU`, `400 PHIEN_DAT_LAI_HET_HAN` | **`POST /api/xac-thuc/kiem-tra-ma-dat-lai`** nhận `{ email, ma }`, đúng mã mới trả `{ token }` dùng một lần trong 10 phút; sau đó **`POST /api/xac-thuc/dat-lai-mat-khau`** (`NguoiDung.datLaiMatKhau`) |
| 15 | `PATCH /api/v1/nguoi-dung/toi` (`nguoi_dung.routes.ts:16`) | Đã đăng nhập | Body: `{ ho_ten?, so_dien_thoai?, tinh_thanh?, quan_huyen? }` → `200` | `400`, `401` | **`PATCH /api/nguoi-dung/toi`** (`NguoiDung.capNhatHoSo(hoTen, soDienThoai, khuVuc)`) |
| 16 | `POST /api/v1/nguoi-dung/toi/anh-dai-dien` (`L22`) | Đã đăng nhập | Multipart `tep` (≤2MB, JPG/PNG/WebP) → `200` | `413 TEP_QUA_LON`, `415 LOAI_TEP_KHONG_HOP_LE` | **`POST /api/nguoi-dung/toi/anh-dai-dien`** |
| 17 | `POST /api/v1/nguoi-dung/toi/doi-mat-khau` (`L28`) | Đã đăng nhập | Body: `{ mat_khau_cu, mat_khau_moi }` → `200` | `400 MAT_KHAU_YEU`, `401 SAI_THONG_TIN_DANG_NHAP` | **`POST /api/nguoi-dung/toi/doi-mat-khau`** (`NguoiDung.doiMatKhau`) |
| 18 | `DELETE /api/v1/nguoi-dung/toi` (`L34`) | Đã đăng nhập | Soft-delete `DA_XOA` → `200` | `409 CHUYEN_TRANG_THAI_SAI` | **`DELETE /api/nguoi-dung/toi`** (`NguoiDung.voHieuHoaTaiKhoan`) |

### 2.3. Tìm kiếm, Hồ sơ Gia sư, Môn dạy, Lịch rảnh, Giấy tờ & Mục yêu thích (`GiaSu`, `GiaSuMonHoc`, `LichRanh`, `GiayToGiaSu`, `MucYeuThich`)

| # | Endpoint cũ (`gia_su.routes.ts`) | Vai trò cũ | Request / Response cũ | Mã lỗi cũ | Đề xuất REST .NET 10 (chuẩn `03-class-v4.drawio`) [ĐỀ XUẤT] |
| :-: | :--- | :--- | :--- | :--- | :--- |
| 19 | `GET /api/v1/gia-su` (`L29`) | Công khai | Query lọc + phân trang → `{ du_lieu, meta }` | `400` | **`GET /api/gia-su`** (`HocSinh.timKiemGiaSu(monHoc, capLop, khuVuc, ...)`) |
| 20 | `GET /api/v1/gia-su/gan-day` (`L157`) | Công khai | Query `lat, lng, ban_kinh_km` → `{ du_lieu, meta }` | `400` | **`GET /api/gia-su/gan-day`** *(hoặc gộp tham số tọa độ vào `GET /api/gia-su`)* |
| 21 | `GET /api/v1/gia-su/goi-y` (`L163`) | `NGUOI_DUNG` | Query `so_luong` → `200` | `401`, `403` | **`GET /api/gia-su/goi-y`** (Vai trò: `HOC_SINH`) |
| 22 | `GET /api/v1/gia-su/:id` (`L171`) | Công khai | Chi tiết hồ sơ công khai → `200` | `404 KHONG_TIM_THAY` | **`GET /api/gia-su/{id}`** |
| 23 | `GET /api/v1/gia-su/:id/lich-ranh` (`L177`) | Công khai | Query `tu_ngay?, den_ngay?` → khung giờ trống | `400`, `404` | **`GET /api/gia-su/{id}/khung-gio-trong`** (`LichRanh.layKhungGioTrong(ngay)`) |
| 24 | `GET /api/v1/gia-su/:id/danh-gia` (`L186`) | Công khai | Query `trang, kich_thuoc_trang` → `{ du_lieu, meta }` | `404` | **`GET /api/gia-su/{id}/danh-gia`** |
| 25 | `GET /api/v1/gia-su/toi` (`L35`) | `GIA_SU` | Hồ sơ của gia sư đang đăng nhập → `200` | `401`, `403` | **`GET /api/gia-su/toi`** |
| 26 | `PUT /api/v1/gia-su/toi` (`L42`) | `GIA_SU` | Cập nhật thông tin hồ sơ + `TaiKhoanNganHang` → `200` | `400` | **`PUT /api/gia-su/toi`** (bao gồm `hinhThucDay: ["TRUC_TUYEN", "TRUC_TIEP"]`, `taiKhoanNganHang`) |
| 27 | `POST /api/v1/gia-su/toi/gui-duyet` (`L120`) | `GIA_SU` | Gửi duyệt hồ sơ → `200` | `409 CHUYEN_TRANG_THAI_SAI`, `422 HO_SO_CHUA_DAY_DU` | **`POST /api/gia-su/toi/gui-duyet`** (`GiaSu.capNhatVaGuiDuyetHoSo`) |
| 28 | `PUT /api/v1/gia-su/toi/mon-hoc` (`L50`) | `GIA_SU` | Body `{ ds_mon_day }` → `200` | `400` | **`PUT /api/gia-su/toi/mon-hoc`** (cấu hình `GiaSuMonHoc { monHocId, capLop, giaMoiGio }`) |
| 29 | `GET /api/v1/gia-su/toi/lich-ranh` (`L58`) | `GIA_SU` | `{ ds_quy_tac, ds_ngoai_le }` → `200` | `401`, `403` | **`GET /api/gia-su/toi/lich-ranh`** (`dsLichLapHangTuan`, `dsLichNgayCuThe`) |
| 30 | `PUT /api/v1/gia-su/toi/lich-ranh` (`L65`) | `GIA_SU` | Body `{ ds_quy_tac }` → `200` | `400`, `422 LICH_RANH_CHONG_NHAU` | **`PUT /api/gia-su/toi/lich-lap-hang-tuan`** (`LichLapHangTuan`, `thuTrongTuan 1..7`) |
| 31 | `POST /api/v1/gia-su/toi/lich-ranh/ngoai-le` (`L73`) | `GIA_SU` | Body `{ ngay, loai, gio_bat_dau?, gio_ket_thuc? }` → `201` | `400` | **`POST /api/gia-su/toi/lich-ngay-cu-the`** (`LichNgayCuThe`, `loai: "BO_SUNG" \| "NGHI_PHEP"`) |
| 32 | `DELETE /api/v1/gia-su/toi/lich-ranh/ngoai-le/:id` (`L81`) | `GIA_SU` | Xóa lịch ngày cụ thể → `200` | `403`, `404` | **`DELETE /api/gia-su/toi/lich-ngay-cu-the/{id}`** |
| 33 | `GET /api/v1/gia-su/toi/giay-to` (`L89`) | `GIA_SU` | Danh sách `GiayToGiaSu[]` → `200` | `401`, `403` | **`GET /api/gia-su/toi/giay-to`** |
| 34 | `POST /api/v1/gia-su/toi/giay-to` (`L96`) | `GIA_SU` | Multipart `tep` (≤5MB) + `loai` → `201` | `400`, `413`, `415` | **`POST /api/gia-su/toi/giay-to`** (Lưu kho **private**) |
| 35 | `DELETE /api/v1/gia-su/toi/giay-to/:id` (`L104`) | `GIA_SU` | Xóa giấy tờ → `200` | `403`, `404` | **`DELETE /api/gia-su/toi/giay-to/{id}`** |
| 36 | `GET /api/v1/gia-su/toi/giay-to/:id/tep` (`L112`) | `GIA_SU`, `QUAN_TRI` | Stream binary → `200` | `403`, `404` | **`GET /api/giay-to/{id}/url-xem`** (`GiayToGiaSu.xemTep()` → trả **Signed URL có thời hạn hết hạn** hoặc stream qua token ngắn hạn) |
| 37–39 | `GET /api/v1/gia-su/toi/dat-lich` (`L127`), `/thu-nhap` (`L135`), `/rut-tien` (`L142, 149`) | `GIA_SU` | Lịch dạy, thống kê thu nhập, tạo/xem rút tiền | `422 RUT_TIEN_DUOI_TOI_THIEU`, `422 SO_DU_KHONG_DU` | **`GET /api/gia-su/toi/thu-nhap`**, **`GET /api/yeu-cau-rut-tien`**, **`POST /api/yeu-cau-rut-tien`** (`GiaSu.taoYeuCauRutTien(soTien)`) |
| 40–42 | `GET /api/v1/yeu-thich` (`L195`), `POST /api/v1/yeu-thich/:gia_su_id` (`L202`), `DELETE /api/v1/yeu-thich/:gia_su_id` (`L210`) | `NGUOI_DUNG` | Danh sách / Thêm / Xóa yêu thích | `404` | **`GET /api/muc-yeu-thich`**, **`POST /api/muc-yeu-thich/{giaSuId}`**, **`DELETE /api/muc-yeu-thich/{giaSuId}`** (`MucYeuThich.themYeuThich` / `xoaYeuThich`, vai trò `HOC_SINH`) |

### 2.4. Đơn đặt lịch, Lịch lặp, Phòng học, Đánh giá & Khiếu nại (`DonDatLich`, `DanhGia`, `KhieuNai`)

| # | Endpoint cũ (`dat_lich.routes.ts`, `danh_gia.routes.ts`, `khieu_nai.routes.ts`) | Vai trò cũ | Request / Response cũ | Mã lỗi cũ | Đề xuất REST .NET 10 (chuẩn `03-class-v4.drawio`) [ĐỀ XUẤT] |
| :-: | :--- | :--- | :--- | :--- | :--- |
| 43 | `POST /api/v1/dat-lich` (`dat_lich.routes.ts:26`) | `NGUOI_DUNG` | Body `{ gia_su_id, mon_hoc_id, cap_lop_id, bat_dau_luc, ket_thuc_luc, hinh_thuc, ... }` → `201` | `403 EMAIL_CHUA_XAC_THUC`, `409 KHUNG_GIO_DA_DAT`, `409 DA_DUNG_HOC_THU`, `422 KHUNG_GIO_KHONG_RANH`, `422 DAT_LICH_QUA_SAT`, `422 DAT_LICH_QUA_XA`, `422 THOI_LUONG_KHONG_HOP_LE`, `422 MA_GIAM_GIA_SAI` | **`POST /api/don-dat-lich`** (`HocSinh.taoDonDatLich(giaSuMonHocId, batDauLuc, ketThucLuc, hinhThuc, laBuoiHocThu, maGiamGia?)`, vai trò `HOC_SINH`) |
| 44 | `GET /api/v1/dat-lich` (`L34`) | Đã đăng nhập | Query `trang_thai?, tu_ngay?, den_ngay?, trang, kich_thuoc_trang` → `{ du_lieu, meta }` | `401`, `403` | **`GET /api/don-dat-lich`** |
| 45 | `POST /api/v1/dat-lich/lap-hang-tuan/kiem-tra` (`L41`) | `NGUOI_DUNG` | Body kiểm tra 2..12 tuần → `200` | `400`, `404` | **`POST /api/don-dat-lich/lap-hang-tuan/kiem-tra`** (Vai trò `HOC_SINH`) |
| 46 | `POST /api/v1/dat-lich/lap-hang-tuan` (`L49`) | `NGUOI_DUNG` | Tạo chuỗi 2..12 đơn nguyên tử → `201` | `403`, `409`, `422` | **`POST /api/don-dat-lich/lap-hang-tuan`** (`HocSinh.datLichLapHangTuan(giaSuMonHocId, batDauLuc, soTuan)`) |
| 47 | `GET /api/v1/dat-lich/:id` (`L57`) | Đã đăng nhập | Chi tiết đơn → `200` | `403`, `404` | **`GET /api/don-dat-lich/{id}`** |
| 48 | `POST /api/v1/dat-lich/:id/xac-nhan` (`L64`) | `GIA_SU` | Gia sư xác nhận đơn → `200` | `403`, `404`, `409 CHUYEN_TRANG_THAI_SAI` | **`POST /api/don-dat-lich/{id}/xac-nhan`** (`DonDatLich.xacNhan()`) |
| 49 | `POST /api/v1/dat-lich/:id/tu-choi` (`L72`) | `GIA_SU` | Body `{ ly_do? }` → `200` | `403`, `404`, `409` | **`POST /api/don-dat-lich/{id}/tu-choi`** (`DonDatLich.tuChoi(lyDo)`) |
| 50 | `POST /api/v1/dat-lich/:id/huy` (`L80`) | `NGUOI_DUNG`, `GIA_SU` | Body `{ ly_do }` → `200` | `403`, `404`, `409` | **`POST /api/don-dat-lich/{id}/huy`** (`DonDatLich.huy(lyDo)`) |
| 51–52 | `POST /api/v1/dat-lich/:id/doi-lich` (`L88`), `/doi-lich/phan-hoi` (`L99`) | `NGUOI_DUNG`, `GIA_SU` | Body `{ bat_dau_moi, ket_thuc_moi }` → `201` / `{ dong_y }` → `200` | `409 KHUNG_GIO_DA_DAT`, `422 KHONG_DUOC_DOI_LICH` | **`POST /api/don-dat-lich/{id}/doi-lich`** (`DonDatLich.doiLich(batDauMoi, ketThucMoi)`) |
| 53 | `POST /api/v1/dat-lich/:id/hoan-thanh` (`L110`) | `GIA_SU` | Gia sư báo hoàn thành → `200` | `403`, `409` | **`POST /api/don-dat-lich/{id}/bao-hoan-thanh`** (`GiaSu.baoHoanThanh(donDatLich)`) |
| 54 | `POST /api/v1/dat-lich/:id/xac-nhan-hoan-thanh` (`L118`) | `NGUOI_DUNG` | Học sinh xác nhận hoàn thành & giải ngân → `200` | `403`, `409` | **`POST /api/don-dat-lich/{id}/xac-nhan-hoan-thanh`** (`HocSinh.xacNhanHoanThanh` → `DonDatLich.hoanThanhVaGiaiNgan()`) |
| 55 | `POST /api/v1/dat-lich/:id/ma-giam-gia` (`L126`) | `NGUOI_DUNG` | Body `{ ma_giam_gia }` → `200` | `409`, `422 MA_GIAM_GIA_SAI` | **`POST /api/don-dat-lich/{id}/ma-giam-gia`** (`DonDatLich.apDungMaGiamGia`) |
| 56 | `GET /api/v1/dat-lich/:id/phong-hoc` (`L137`) | `NGUOI_DUNG`, `GIA_SU` | Lấy link Jitsi trong khung `-15p/+30p` → `200` | `403 CHUA_DEN_GIO_VAO_LOP`, `409` | **`GET /api/don-dat-lich/{id}/phong-hoc`** (`UC_VaoPhongHoc`) |
| 57–58 | `POST /api/v1/dat-lich/:id/danh-gia` (`L145`), `GET /api/v1/dat-lich/:id/danh-gia` (`L156`) | `NGUOI_DUNG` / Đã đăng nhập | Body `{ diem_danh_gia, binh_luan }` → `201` | `403 CHUA_DUOC_DANH_GIA`, `409 DA_DANH_GIA` | **`POST /api/don-dat-lich/{id}/danh-gia`** (`HocSinh.taoDanhGia(donDatLich, diem, binhLuan)`), **`GET /api/don-dat-lich/{id}/danh-gia`** |
| 59–61 | `PUT /api/v1/danh-gia/:id` (`danh_gia.routes.ts:18`), `POST /api/v1/danh-gia/:id/phan-hoi` (`L28`), `POST /api/v1/danh-gia/:id/bao-cao` (`L38`) | `NGUOI_DUNG` / `GIA_SU` / Đã đăng nhập | Sửa đánh giá (48h), phản hồi (1 lần), báo cáo | `403`, `404`, `409` | **`PUT /api/danh-gia/{id}`** (`DanhGia.suaDanhGia`), **`POST /api/danh-gia/{id}/phan-hoi`** (`DanhGia.phanHoi`), **`POST /api/danh-gia/{id}/bao-cao`** (`UC_BaoCaoDanhGia`) |
| 62–65 | `POST /api/v1/dat-lich/:id/khieu-nai` (`dat_lich.routes.ts:163`), `GET /api/v1/khieu-nai` (`khieu_nai.routes.ts:17`), `GET /api/v1/khieu-nai/:id` (`L23`), `POST /api/v1/khieu-nai/:id/giai-quyet` (`L29`) | `NGUOI_DUNG`, `GIA_SU`, `QUAN_TRI` | Tạo/Xem/Giải quyết khiếu nại | `409 DA_CO_KHIEU_NAI`, `422 QUA_HAN_KHIEU_NAI` | **`POST /api/don-dat-lich/{id}/khieu-nai`** (`NguoiDungThamGia.taoKhieuNai`), **`GET /api/khieu-nai`**, **`GET /api/khieu-nai/{id}`**, **`POST /api/khieu-nai/{id}/giai-quyet`** (`KhieuNai.giaiQuyet`) |

### 2.5. Thanh toán, Ví nội bộ & Mã giảm giá (`ThanhToan`, `TaiKhoanVi`, `GiaoDichVi`, `MaGiamGia`)

| # | Endpoint cũ (`thanh_toan.routes.ts`) | Vai trò cũ | Request / Response cũ | Mã lỗi cũ | Đề xuất REST .NET 10 (chuẩn `03-class-v4.drawio`) [ĐỀ XUẤT] |
| :-: | :--- | :--- | :--- | :--- | :--- |
| 66 | `GET /api/v1/thanh-toan/cau-hinh` (`L18`) | Công khai | `{ che_do_thanh_toan, vnpay_san_sang, mock_cho_phep }` | — | **`GET /api/thanh-toan/cau-hinh`** |
| 67 | `POST /api/v1/thanh-toan/tao-thanh-toan` (`L23`) | `NGUOI_DUNG` | Body `{ dat_lich_id, phuong_thuc, ma_giam_gia? }` → `201 { thanh_toan, url_thanh_toan }` | `403`, `409 THANH_TOAN_DA_XU_LY`, `422 SO_DU_KHONG_DU` | **`POST /api/thanh-toan`** (`ThanhToan.taoUrlThanhToan(donDatLich, phuongThuc)` với `phuongThuc: "VNPAY" \| "VI_NOI_BO" \| "GIA_LAP"`) |
| 68–70 | `GET /api/v1/thanh-toan/vnpay/ipn` (`L37`), `/vnpay/return` (`L42`), `/mock/xac-nhan` (`L31`) | Công khai (VNPay callback) | Query `vnp_*` → `200` / `302` | `400 CHU_KY_THANH_TOAN_SAI`, `400 SAI_SO_TIEN_THANH_TOAN` | **`GET /api/thanh-toan/vnpay/ipn`**, **`GET /api/thanh-toan/vnpay/return`** (`ThanhToan.xuLyVnpayCallback`), **`GET /api/thanh-toan/gia-lap/xac-nhan`** |
| 71 | `GET /api/v1/thanh-toan` (`L47`) | Đã đăng nhập | Lịch sử thanh toán → `{ du_lieu, meta }` | `401`, `403` | **`GET /api/thanh-toan`** (`NguoiDungThamGia.xemLichSuThanhToan()`) |
| 72 | `GET /api/v1/thanh-toan/:id/hoa-don` (`L54`) | Đã đăng nhập | Tải PDF hóa đơn → `200 application/pdf` | `403`, `404` | **`GET /api/thanh-toan/{id}/hoa-don`** (`ThanhToan.xuatHoaDonPdf()`) |
| 73–74 | `GET /api/v1/vi` (`L66`), `POST /api/v1/vi/nap-tien` (`L68`) | `NGUOI_DUNG` | Xem số dư + 30 GD / Nạp tiền `10k..50M` | `400`, `401` | **`GET /api/tai-khoan-vi`** (`TaiKhoanVi.laySoDu()`), **`POST /api/tai-khoan-vi/nap-tien`** (`TaiKhoanVi.napTienVi(soTien)`) |
| 75 | `POST /api/v1/ma-giam-gia/kiem-tra` (`L76`) | `NGUOI_DUNG` | Body `{ ma, so_tien_dat_lich }` → `200` | `422 MA_GIAM_GIA_SAI` | **`POST /api/ma-giam-gia/kiem-tra`** (`MaGiamGia.kiemTraHopLe(giaTriDon)`) |

### 2.6. Hội thoại, Tin nhắn, Thông báo & Chatbot (`HoiThoai`, `TinNhan`, `ThongBao`, `UC_ChatbotAI`)

| # | Endpoint cũ (`tin_nhan.routes.ts`, `thong_bao.routes.ts`, `chatbot.routes.ts`) | Vai trò cũ | Request / Response cũ | Mã lỗi cũ | Đề xuất REST .NET 10 (chuẩn `03-class-v4.drawio`) [ĐỀ XUẤT] |
| :-: | :--- | :--- | :--- | :--- | :--- |
| 76–77 | `GET /api/v1/hoi-thoai` (`tin_nhan.routes.ts:17`), `POST /api/v1/hoi-thoai` (`L19`) | Đã đăng nhập | Danh sách / Mở hoặc lấy hội thoại | `404`, `422 KHONG_DUOC_TU_THAO_TAC` | **`GET /api/hoi-thoai`**, **`POST /api/hoi-thoai`** (`HoiThoai.moHoacLayHoiThoai(hocSinh, giaSu)`) |
| 78–80 | `GET /api/v1/hoi-thoai/:id/tin-nhan` (`L25`), `POST /api/v1/hoi-thoai/:id/tin-nhan` (`L34`), `POST /api/v1/hoi-thoai/:id/da-doc` (`L43`) | Đã đăng nhập | Lấy tin nhắn / Gửi tin (lọc gian lận) / Đánh dấu đã đọc | `403`, `404` | **`GET /api/hoi-thoai/{id}/tin-nhan`**, **`POST /api/hoi-thoai/{id}/tin-nhan`** (`NguoiDungThamGia.guiTinNhan`), **`POST /api/hoi-thoai/{id}/da-doc`** (`TinNhan.danhDauDaDoc`) |
| 81–84 | `GET /api/v1/thong-bao` (`thong_bao.routes.ts:12`), `/chua-doc` (`L18`), `/doc-tat-ca` (`L20`), `/:id/da-doc` (`L22`) | Đã đăng nhập | Danh sách thông báo / Đếm chưa đọc / Đánh dấu đã đọc | `404` | **`GET /api/thong-bao`**, **`GET /api/thong-bao/chua-doc`** (`ThongBao.demSoChuaDoc`), **`POST /api/thong-bao/doc-tat-ca`**, **`POST /api/thong-bao/{id}/da-doc`** (`ThongBao.danhDauDaDoc`) |
| 85 | `POST /api/v1/chatbot/tin-nhan` (`chatbot.routes.ts:23`) | Công khai | Body `{ noi_dung, lich_su? }` → `{ tra_loi, goi_y_gia_su, cau_hoi_goi_y }` | `429 QUA_GIOI_HAN_YEU_CAU` | **`POST /api/chatbot/tin-nhan`** (`UC_ChatbotAI`) |

### 2.7. Quản trị hệ thống (`QuanTriVien` — 34 routes trong `quan_tri.routes.ts`)

| # | Endpoint cũ (`quan_tri.routes.ts`) | Vai trò cũ | Hành động trên `QuanTriVien` (`03-class-v4.drawio:243-250`) & `01-use-case.drawio` | Đề xuất REST .NET 10 (`VaiTro = QUAN_TRI`) [ĐỀ XUẤT] |
| :-: | :--- | :--- | :--- | :--- |
| 86–89 | `GET /api/v1/quan-tri/gia-su` (`L43`), `POST .../chap-thuan` (`L50`), `POST .../tu-choi` (`L57`), `POST /api/v1/quan-tri/giay-to/:id/duyet` (`L64`) | `QUAN_TRI` | `duyetHoSoGiaSu(giaSu, chapThuan, lyDo)`, `duyetGiayTo(giayTo, trangThai)` | **`GET /api/quan-tri/gia-su`**, **`POST /api/quan-tri/gia-su/{id}/duyet`**, **`POST /api/quan-tri/giay-to/{id}/duyet`** |
| 90–97 | `GET/POST/PATCH/DELETE /api/v1/quan-tri/mon-hoc` (`L71-96`), `.../cap-lop` (`L98-123`) | `QUAN_TRI` | `MonHoc.capNhatMonHoc(ten, dangHoatDong)` (`UC_QuanLyDanhMuc`) | **`GET /api/quan-tri/mon-hoc`**, **`POST /api/quan-tri/mon-hoc`**, **`PATCH /api/quan-tri/mon-hoc/{id}`**, **`DELETE /api/quan-tri/mon-hoc/{id}`** *(bỏ CRUD `cap-lop` vì v4 dùng enum `CapLop`)* |
| 98–103 | `GET /api/v1/quan-tri/giao-dich` (`L125`), `POST .../hoan-tien` (`L132`), `GET /api/v1/quan-tri/rut-tien` (`L139`), `POST .../chi-tra` (`L145`), `POST .../tu-choi` (`L152`), `GET /api/v1/quan-tri/xuat/giao-dich.csv` (`L211`) | `QUAN_TRI` | `hoanTienThuCong(thanhToan, soTien)`, `xuLyRutTien(yeuCau, chapThuan)` | **`GET /api/quan-tri/thanh-toan`**, **`POST /api/quan-tri/thanh-toan/{id}/hoan-tien`**, **`GET /api/quan-tri/yeu-cau-rut-tien`**, **`POST /api/quan-tri/yeu-cau-rut-tien/{id}/xu-ly`**, **`GET /api/quan-tri/thanh-toan/xuat-csv`** |
| 104 | `GET /api/v1/quan-tri/tong-quan` (`L160`) | `QUAN_TRI` | `UC_TongQuanBaoCao` | **`GET /api/quan-tri/tong-quan`** |
| 105–110 | `GET /api/v1/quan-tri/nguoi-dung` (`L168`), `GET .../:id` (`L175`), `POST/PATCH .../:id/khoa` (`L182,189`), `POST/PATCH .../:id/mo-khoa` (`L196,203`) | `QUAN_TRI` | `khoaTaiKhoan(nguoiDung, lyDo)`, `moKhoaTaiKhoan(nguoiDung)` | **`GET /api/quan-tri/nguoi-dung`**, **`GET /api/quan-tri/nguoi-dung/{id}`**, **`POST /api/quan-tri/nguoi-dung/{id}/khoa`**, **`POST /api/quan-tri/nguoi-dung/{id}/mo-khoa`** |
| 111–113 | `GET /api/v1/quan-tri/khieu-nai` (`L219`), `GET .../:id` (`L226`), `POST .../:id/giai-quyet` (`L233`) | `QUAN_TRI` | `giaiQuyetKhieuNai(khieuNai, cachGiaiQuyet)` | Dùng chung **`GET /api/khieu-nai`**, **`GET /api/khieu-nai/{id}`**, **`POST /api/khieu-nai/{id}/giai-quyet`** + bổ sung **`POST /api/quan-tri/danh-gia/{id}/kiem-duyet`** (`QuanTriVien.kiemDuyetDanhGia(danhGia, biAn, lyDoAn)`) |
| 114–119 | `GET/POST/PATCH /api/v1/quan-tri/quan-tri-vien` (`L244-265`), `GET /api/v1/quan-tri/nhat-ky` (`L268`), `GET/PUT /api/v1/quan-tri/cau-hinh` (`L276-287`) | `QUAN_TRI` | `UC_QuanLyQuanTriVien`, `UC_NhatKyKiemToan`, `UC_CauHinhHeThong` | **`GET/POST/PATCH /api/quan-tri/quan-tri-vien`**, **`GET /api/quan-tri/nhat-ky`**, **`GET/PUT /api/quan-tri/cau-hinh`** |
