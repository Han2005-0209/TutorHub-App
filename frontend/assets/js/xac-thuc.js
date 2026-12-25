/**
 * Phần dùng chung của các trang đăng nhập, đăng ký, xác thực email và quên mật khẩu.
 */
import { layAccessTokenConHan } from './api.js';
import { layNguoiDungHienTai, layTrangChinhTheoVaiTro } from './giao-dien.js';

export const lay = (id) => document.getElementById(id);

/** Trang cần mở sau khi đăng nhập: trang đang xem dở (?tiepTuc=, chỉ trong TutorHub) hoặc trang chính của vai trò. */
export function trangSauDangNhap(vaiTro) {
  const tiepTuc = new URLSearchParams(window.location.search).get('tiepTuc');
  if (tiepTuc && URL.canParse(tiepTuc, window.location.origin)) {
    const dich = new URL(tiepTuc, window.location.origin);
    const laCongVaiTroKhac = ['HOC_SINH', 'GIA_SU', 'QUAN_TRI']
      .filter((v) => v !== vaiTro)
      .some((v) => dich.pathname === layTrangChinhTheoVaiTro(v));
    if (dich.origin === window.location.origin && !laCongVaiTroKhac) return dich.href;
  }
  return layTrangChinhTheoVaiTro(vaiTro);
}

/** Chuyển tiếp ?tiepTuc= sang trang đăng ký / đăng nhập / xác thực. */
export function kemTiepTuc(duongDan) {
  const tiepTuc = new URLSearchParams(window.location.search).get('tiepTuc');
  return tiepTuc ? `${duongDan}?tiepTuc=${encodeURIComponent(tiepTuc)}` : duongDan;
}

/** Người đã đăng nhập thì không cần xem lại trang đăng nhập / đăng ký. */
export async function chuyenHuongNeuDaDangNhap() {
  const nguoiDung = layNguoiDungHienTai();
  if (nguoiDung && (await layAccessTokenConHan())) {
    window.location.replace(trangSauDangNhap(nguoiDung.vaiTro));
  }
}

/** Hiện thông báo lỗi hoặc thành công trên biểu mẫu. */
export function hienThongBao(noiDung, loai = 'danger') {
  const hop = lay('hop-thong-bao');
  hop.className = `alert alert-${loai}`;
  hop.textContent = noiDung;
  hop.hidden = !noiDung;
}

/** Khóa nút trong lúc gửi để không bấm trùng, xong thì trả lại nhãn cũ. */
export async function chayVoiNut(nut, nhanDangChay, viec) {
  const nhanCu = nut.textContent;
  nut.disabled = true;
  nut.textContent = nhanDangChay;
  try {
    return await viec();
  } finally {
    nut.disabled = false;
    nut.textContent = nhanCu;
  }
}

/** Thêm nút Hiện / Ẩn vào mọi ô mật khẩu nằm trong khung .o-mat-khau. */
export function ganNutHienMatKhau() {
  document.querySelectorAll('.o-mat-khau').forEach((khung) => {
    const o = khung.querySelector('input');
    const nut = document.createElement('button');
    nut.type = 'button';
    nut.className = 'nut-lien-ket';
    const capNhat = (hien) => {
      o.type = hien ? 'text' : 'password';
      nut.textContent = hien ? 'Ẩn' : 'Hiện';
      nut.setAttribute('aria-label', hien ? 'Ẩn mật khẩu' : 'Hiện mật khẩu');
    };
    nut.addEventListener('click', () => capNhat(o.type === 'password'));
    capNhat(false);
    khung.append(nut);
  });
}

/** Trả về thông báo lỗi, hoặc chuỗi rỗng nếu mật khẩu đạt yêu cầu (khớp luật của API). */
export function loiMatKhau(matKhau) {
  const dat = matKhau.length >= 8 && matKhau.length <= 72 && /[A-Za-z]/.test(matKhau) && /\d/.test(matKhau);
  return dat ? '' : 'Mật khẩu cần ít nhất 8 ký tự, gồm cả chữ và số.';
}

/** Trả về thông báo lỗi, hoặc chuỗi rỗng nếu là số điện thoại Việt Nam hợp lệ (khớp luật của API). */
export function loiSoDienThoai(so) {
  const dat = /^(0|\+84)[0-9]{9}$/.test(so.replace(/[\s.-]/g, ''));
  return dat ? '' : 'Số điện thoại chưa đúng, ví dụ 0901234567.';
}

/**
 * Màn hình nhập mã 6 số dùng chung (#form-ma, #o-ma, #loi-ma, #btn-xac-nhan-ma, #btn-gui-lai).
 * Nhập đủ 6 số thì tự kiểm tra. `kiemTra(ma)` và `guiLai()` ném lỗi nếu thất bại.
 */
export function khoiTaoNhapMa({ kiemTra, guiLai }) {
  const o = lay('o-ma');
  const loi = lay('loi-ma');
  const nutGuiLai = lay('btn-gui-lai');
  const nutXacNhan = lay('btn-xac-nhan-ma');
  let dongHo = null;
  let dangKiemTra = false;

  function demNguoc(giay = 60) {
    clearInterval(dongHo);
    const hetLuc = Date.now() + giay * 1000;
    const capNhat = () => {
      const con = Math.ceil((hetLuc - Date.now()) / 1000);
      nutGuiLai.disabled = con > 0;
      nutGuiLai.textContent = con > 0 ? `Gửi lại mã sau ${con} giây` : 'Gửi lại mã';
      if (con <= 0) clearInterval(dongHo);
    };
    capNhat();
    dongHo = setInterval(capNhat, 1000);
  }

  function batDau(giay) {
    o.value = '';
    loi.textContent = '';
    demNguoc(giay);
    o.focus();
  }

  async function xacNhan() {
    if (dangKiemTra) return;
    if (o.value.length !== 6) {
      loi.textContent = 'Vui lòng nhập đủ 6 chữ số.';
      o.focus();
      return;
    }
    dangKiemTra = true;
    loi.textContent = '';
    try {
      await chayVoiNut(nutXacNhan, 'Đang kiểm tra...', () => kiemTra(o.value));
    } catch (err) {
      loi.textContent = err.message;
      o.value = '';
      o.focus();
    } finally {
      dangKiemTra = false;
    }
  }

  o.addEventListener('input', () => {
    o.value = o.value.replace(/\D/g, '').slice(0, 6);
    if (o.value) loi.textContent = '';
    if (o.value.length === 6) xacNhan();
  });
  lay('form-ma').addEventListener('submit', (suKien) => {
    suKien.preventDefault();
    xacNhan();
  });
  nutGuiLai.addEventListener('click', async () => {
    nutGuiLai.disabled = true;
    try {
      batDau(await guiLai());
    } catch (err) {
      loi.textContent = err.message;
      nutGuiLai.disabled = false;
    }
  });

  return { batDau };
}
