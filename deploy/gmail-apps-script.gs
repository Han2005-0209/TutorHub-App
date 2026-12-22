/**
 * Gửi email OTP của TutorHub từ chính Gmail này.
 *
 * Cài đặt (làm một lần tại https://script.google.com):
 *  1. Tạo dự án mới, xóa hết mã có sẵn, dán toàn bộ tệp này, bấm Lưu.
 *  2. Chọn hàm "thietLap" rồi bấm Chạy, cho phép quyền gửi email.
 *     Nhật ký thực thi hiện KHÓA BÍ MẬT; hộp thư của bạn nhận một email thử.
 *  3. Triển khai > Tùy chọn triển khai mới > Ứng dụng web.
 *     Thực thi bằng: Tôi. Người có quyền truy cập: Bất kỳ ai.
 *  4. Trên Render (tutorhub-api > Environment) thêm:
 *       GMAIL_SCRIPT_URL = đường link kết thúc bằng /exec
 *       GMAIL_SCRIPT_KEY = khóa bí mật ở bước 2
 *
 * Không ghi khóa vào mã nguồn. Chạy lại "thietLap" sẽ hiện lại khóa cũ; chạy "doiKhoa" để đổi khóa mới.
 */
function thietLap() {
  var kho = PropertiesService.getScriptProperties();
  if (!kho.getProperty('KHOA')) taoKhoa_(kho);
  MailApp.sendEmail({
    to: Session.getEffectiveUser().getEmail(),
    subject: '[TutorHub] Gmail đã sẵn sàng gửi mã OTP',
    body: 'Nếu bạn đọc được email này thì phần gửi email đã hoạt động.',
    name: 'TutorHub',
  });
  console.log('KHÓA BÍ MẬT (dán vào GMAIL_SCRIPT_KEY trên Render): ' + kho.getProperty('KHOA'));
}

function doiKhoa() {
  var kho = PropertiesService.getScriptProperties();
  taoKhoa_(kho);
  console.log('KHÓA MỚI (cập nhật GMAIL_SCRIPT_KEY trên Render): ' + kho.getProperty('KHOA'));
}

function taoKhoa_(kho) {
  kho.setProperty('KHOA', (Utilities.getUuid() + Utilities.getUuid()).replace(/-/g, ''));
}

function doPost(e) {
  try {
    var yeuCau = JSON.parse(e.postData.contents);
    var khoa = PropertiesService.getScriptProperties().getProperty('KHOA');
    if (!khoa || yeuCau.khoa !== khoa) return traLoi_({ ok: false, loi: 'SAI_KHOA' });

    var den = String(yeuCau.den || '').trim();
    var tieuDe = String(yeuCau.tieuDe || '');
    // Mỗi lần chỉ gửi một người và chỉ gửi email của TutorHub
    if (!/^[^\s@,;<>]+@[^\s@,;<>]+\.[^\s@,;<>]+$/.test(den)) return traLoi_({ ok: false, loi: 'EMAIL_KHONG_HOP_LE' });
    if (tieuDe.indexOf('[TutorHub]') !== 0) return traLoi_({ ok: false, loi: 'TIEU_DE_KHONG_HOP_LE' });
    if (MailApp.getRemainingDailyQuota() < 1) return traLoi_({ ok: false, loi: 'HET_LUOT_TRONG_NGAY' });

    MailApp.sendEmail({
      to: den,
      subject: tieuDe,
      body: 'Vui lòng mở email này bằng ứng dụng có hỗ trợ HTML để xem mã xác nhận.',
      htmlBody: String(yeuCau.html || ''),
      name: String(yeuCau.tenGui || 'TutorHub'),
    });
    return traLoi_({ ok: true });
  } catch (err) {
    return traLoi_({ ok: false, loi: String(err) });
  }
}

function traLoi_(noiDung) {
  return ContentService.createTextOutput(JSON.stringify(noiDung)).setMimeType(ContentService.MimeType.JSON);
}
