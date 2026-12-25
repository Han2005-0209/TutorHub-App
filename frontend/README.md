# TutorHub – phần giao diện

Trang web viết bằng HTML, CSS và JavaScript thuần, không cần bước biên dịch. Chạy tại thư mục gốc của dự án:

```powershell
npx serve frontend -l 5173
```

- `index.html` là trang chủ, các trang còn lại ở `pages/`.
- `assets/js/api.js` là nơi duy nhất gọi máy chủ; `assets/js/config.js` giữ địa chỉ API (mặc định `http://localhost:5000/api`).
- `assets/js/giao-dien.js` vẽ thanh điều hướng, thẻ gia sư và chân trang dùng chung.
- `build-render.mjs` ghi địa chỉ API vào `runtime-config.js` khi triển khai.
- `scripts/` có hai công cụ kiểm tra cú pháp và nội dung hiển thị.
