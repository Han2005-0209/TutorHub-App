/**
 * Mọi lời gọi tới máy chủ đều đi qua tệp này: gắn mã đăng nhập, tự gia hạn phiên và đổi lỗi thành câu dễ hiểu.
 */
import { API_BASE_URL } from './config.js';

const KHOA_ACCESS_TOKEN = 'tutorhub_access_token';
const KHOA_REFRESH_TOKEN = 'tutorhub_refresh_token';

let tokenTrongBoNho = null;

export function layAccessToken() {
  if (tokenTrongBoNho) {
    return tokenTrongBoNho;
  }
  try {
    tokenTrongBoNho =
      window.localStorage.getItem(KHOA_ACCESS_TOKEN) ||
      window.sessionStorage.getItem(KHOA_ACCESS_TOKEN);
    return tokenTrongBoNho;
  } catch {
    return null;
  }
}

/** Lưu phiên vào cả localStorage và sessionStorage; giá trị rỗng thì xóa. */
export function luuPhienToken({ accessToken, refreshToken = null }) {
  tokenTrongBoNho = accessToken || null;
  try {
    const dsKho = [window.localStorage, window.sessionStorage];
    for (const kho of dsKho) {
      if (accessToken) {
        kho.setItem(KHOA_ACCESS_TOKEN, accessToken);
      } else {
        kho.removeItem(KHOA_ACCESS_TOKEN);
      }
      if (refreshToken) {
        kho.setItem(KHOA_REFRESH_TOKEN, refreshToken);
      } else if (refreshToken === '') {
        kho.removeItem(KHOA_REFRESH_TOKEN);
      }
    }
  } catch {
    // Bỏ qua khi trình duyệt chặn lưu trữ cục bộ
  }
}

export function xoaPhienToken() {
  tokenTrongBoNho = null;
  try {
    window.localStorage.removeItem(KHOA_ACCESS_TOKEN);
    window.localStorage.removeItem(KHOA_REFRESH_TOKEN);
    window.sessionStorage.removeItem(KHOA_ACCESS_TOKEN);
    window.sessionStorage.removeItem(KHOA_REFRESH_TOKEN);
  } catch {
    // Bỏ qua
  }
}

function docPhanThanToken(token) {
  try {
    const phan = token.split('.')[1].replace(/-/g, '+').replace(/_/g, '/');
    return JSON.parse(window.atob(phan));
  } catch {
    return null;
  }
}

/** Coi như hết hạn sớm 60 giây để không gửi mã vừa hết hạn trên đường đi. */
function tokenConHan(token, soGiayDuPhong = 60) {
  const than = docPhanThanToken(token);
  return Boolean(than?.exp) && than.exp * 1000 - Date.now() > soGiayDuPhong * 1000;
}

function chuTaiKhoan(token) {
  return (token && docPhanThanToken(token)?.sub) || null;
}

/** Kho lưu (localStorage trước, rồi sessionStorage) đang giữ phiên của đúng tài khoản này. */
function dsKhoCungTaiKhoan(chu) {
  try {
    return [window.localStorage, window.sessionStorage].filter(
      (kho) => chuTaiKhoan(kho.getItem(KHOA_ACCESS_TOKEN)) === chu
    );
  } catch {
    return [];
  }
}

/** Đổi mã làm mới lấy phiên mới. Mã làm mới chỉ dùng một lần nên nhiều tab phải dùng chung một lần đổi. */
async function lamMoiPhien(tokenCu) {
  const chu = chuTaiKhoan(tokenCu);
  const dsKho = dsKhoCungTaiKhoan(chu);

  // Tab khác có thể vừa gia hạn xong: dùng lại token đó thay vì gia hạn lần nữa
  const tokenTabKhac = dsKho
    .map((kho) => kho.getItem(KHOA_ACCESS_TOKEN))
    .find((t) => t !== tokenCu && tokenConHan(t));
  if (tokenTabKhac) {
    tokenTrongBoNho = tokenTabKhac;
    return tokenTabKhac;
  }

  const refreshToken = dsKho.map((kho) => kho.getItem(KHOA_REFRESH_TOKEN)).find(Boolean);
  let phanHoi = null;
  if (refreshToken) {
    try {
      phanHoi = await fetch(`${API_BASE_URL}/xac-thuc/lam-moi`, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json', Accept: 'application/json' },
        body: JSON.stringify({ refreshToken }),
      });
    } catch {
      return tokenCu; // Lỗi mạng: giữ phiên để lần sau thử lại
    }
    if (!phanHoi.ok && phanHoi.status !== 400 && phanHoi.status !== 401) {
      return tokenCu; // Máy chủ đang khởi động lại hoặc giới hạn tần suất
    }
  }

  const duLieu = phanHoi?.ok ? (await phanHoi.json().catch(() => null))?.duLieu : null;
  if (!duLieu?.accessToken) {
    tokenTrongBoNho = null;
    for (const kho of dsKho) {
      kho.removeItem(KHOA_ACCESS_TOKEN);
      kho.removeItem(KHOA_REFRESH_TOKEN);
    }
    return null;
  }

  tokenTrongBoNho = duLieu.accessToken;
  for (const kho of dsKho) {
    kho.setItem(KHOA_ACCESS_TOKEN, duLieu.accessToken);
    kho.setItem(KHOA_REFRESH_TOKEN, duLieu.refreshToken);
  }
  return duLieu.accessToken;
}

let luotLamMoiDangChay = null;

/** Gia hạn phiên; nhiều yêu cầu hoặc nhiều tab cùng lúc chỉ gia hạn một lần. */
function lamMoiPhienMotLan(tokenCu) {
  if (!luotLamMoiDangChay) {
    const chay = () => lamMoiPhien(tokenCu);
    const luot = navigator.locks ? navigator.locks.request('tutorhub-lam-moi-phien', chay) : chay();
    luotLamMoiDangChay = Promise.resolve(luot).finally(() => {
      luotLamMoiDangChay = null;
    });
  }
  return luotLamMoiDangChay;
}

/** Trả về access token còn hạn (tự gia hạn khi sắp hết), hoặc null nếu phải đăng nhập lại. */
export async function layAccessTokenConHan() {
  const token = layAccessToken();
  return !token || tokenConHan(token) ? token : lamMoiPhienMotLan(token);
}

/**
 * Lỗi chuẩn từ TutorHub API ({ loi: { ma, thongBao, chiTiet, maYeuCau } }).
 */
export class LoiApi extends Error {
  constructor({ ma, thongBao, maHttp, chiTiet = [], maYeuCau = '' }) {
    super(thongBao || 'Có lỗi xảy ra, vui lòng thử lại.');
    this.name = 'LoiApi';
    this.ma = ma || 'LOI_HE_THONG';
    this.maHttp = maHttp || 500;
    this.chiTiet = chiTiet;
    this.maYeuCau = maYeuCau;
  }
}

let soRequestDangChoThucDay = 0;

/** Hiện dòng báo máy chủ đang khởi động khi yêu cầu phải chờ lâu. */
function capNhatThanhKhoiDongMayChu(hien) {
  if (typeof document === 'undefined' || !document.body) return;
  const id = 'tutorhub-wakeup-banner';
  let el = document.getElementById(id);
  if (hien) {
    if (!el) {
      el = document.createElement('div');
      el.id = id;
      el.style.cssText =
        'position:fixed;top:14px;left:50%;transform:translateX(-50%);z-index:99999;background:#0f172a;color:#f8fafc;border:1px solid #334155;padding:10px 18px;border-radius:9999px;font-size:13px;font-weight:700;box-shadow:0 12px 32px rgba(15,23,42,.35);display:flex;align-items:center;gap:8px;font-family:system-ui,sans-serif;';
      el.textContent = 'Đang khởi động máy chủ TutorHub, vui lòng chờ giây lát...';
      document.body.appendChild(el);
    }
    el.style.display = 'flex';
  } else if (el) {
    el.style.display = 'none';
  }
}

/**
 * Wrapper fetch tập trung:
 * - Tự động ghép API_BASE_URL
 * - Tự động gắn Header `Authorization: Bearer <token>` (KHÔNG dùng cookie)
 * - Tự động đánh thức & thử lại mượt mà khi Backend Render Free vừa thức dậy (cold start)
 * - Tự động giải mã JSON camelCase và chuẩn hóa lỗi / 401
 */
export async function goiApi(duongDan, tuyChon = {}) {
  const url = duongDan.startsWith('http')
    ? duongDan
    : `${API_BASE_URL}/${duongDan.replace(/^\/+/, '')}`;

  const headers = new Headers(tuyChon.headers || {});
  if (!headers.has('Accept')) {
    headers.set('Accept', 'application/json');
  }

  const laApiXacThuc = duongDan.includes('/xac-thuc/');
  const coTokenRieng = headers.has('Authorization');
  const token = laApiXacThuc ? layAccessToken() : await layAccessTokenConHan();
  if (token && !coTokenRieng) {
    headers.set('Authorization', `Bearer ${token}`);
  }

  let body = tuyChon.body;
  const laFormData = typeof FormData !== 'undefined' && body instanceof FormData;
  if (body && typeof body === 'object' && !laFormData && !(body instanceof Blob)) {
    if (!headers.has('Content-Type')) {
      headers.set('Content-Type', 'application/json');
    }
    body = JSON.stringify(body);
  }

  // Khi chạy trên host miễn phí (Render Free), máy chủ có thể cần 20-45s để tự thức dậy ở lần mở đầu tiên
  const laLocal =
    typeof window !== 'undefined' &&
    (window.location.hostname === 'localhost' || window.location.hostname === '127.0.0.1');
  const method = String(tuyChon.method || 'GET').toUpperCase();
  const coTheThuLai = method === 'GET' || method === 'HEAD' || duongDan.includes('/xac-thuc/');
  const soLanToiDa = coTheThuLai ? (laLocal ? 2 : 12) : 1;
  let phanHoi = null;
  let loiMangCuoi = null;
  let daBatBanner = false;

  try {
    for (let lan = 1; lan <= soLanToiDa; lan++) {
      try {
        phanHoi = await fetch(url, {
          ...tuyChon,
          headers,
          body,
        });
        // Lỗi dạng JSON là do chính API trả về (ví dụ gửi email thất bại), tức máy chủ đã thức: báo ngay, không thử lại
        const laLoiCuaApi = (phanHoi.headers.get('content-type') || '').includes('application/json');
        if (lan < soLanToiDa && !laLoiCuaApi && [502, 503, 504].includes(phanHoi.status)) {
          if (!laLocal && !daBatBanner) {
            daBatBanner = true;
            soRequestDangChoThucDay += 1;
            capNhatThanhKhoiDongMayChu(true);
          }
          await new Promise((r) => setTimeout(r, Math.min(5000, lan * 2000)));
          continue;
        }
        loiMangCuoi = null;
        break;
      } catch (err) {
        loiMangCuoi = err;
        if (lan < soLanToiDa) {
          if (!laLocal && !daBatBanner) {
            daBatBanner = true;
            soRequestDangChoThucDay += 1;
            capNhatThanhKhoiDongMayChu(true);
          }
          await new Promise((r) => setTimeout(r, Math.min(5000, lan * 2000)));
          continue;
        }
      }
    }
  } finally {
    if (daBatBanner) {
      soRequestDangChoThucDay = Math.max(0, soRequestDangChoThucDay - 1);
      if (soRequestDangChoThucDay === 0) {
        capNhatThanhKhoiDongMayChu(false);
      }
    }
  }

  if (loiMangCuoi || !phanHoi) {
    throw new LoiApi({
      ma: 'LOI_KET_NOI_MAY_CHU',
      thongBao: 'Không thể kết nối máy chủ API. Hệ thống có thể đang khởi động lại, vui lòng thử lại sau vài giây.',
      maHttp: 503,
    });
  }

  const loaiNoiDung = phanHoi.headers.get('content-type') || '';
  const duLieuJson = loaiNoiDung.includes('application/json')
    ? await phanHoi.json().catch(() => null)
    : null;

  if (!phanHoi.ok) {
    const thongTinLoi = duLieuJson?.loi || {};

    // 401 kèm mã nghiệp vụ (ví dụ nhập sai mật khẩu xác nhận) không có nghĩa là hết phiên
    const laHetPhien =
      phanHoi.status === 401 && (!thongTinLoi.ma || thongTinLoi.ma === 'CHUA_DANG_NHAP');
    if (laHetPhien && token && !coTokenRieng) {
      const tokenMoi =
        laApiXacThuc || tuyChon.daLamMoiPhien ? null : await lamMoiPhienMotLan(token);
      if (tokenMoi && tokenMoi !== token) {
        return goiApi(duongDan, { ...tuyChon, daLamMoiPhien: true });
      }
      if (!tokenMoi) {
        xoaPhienToken();
        window.dispatchEvent(new CustomEvent('tutorhub:het-phien-dang-nhap', { detail: { url } }));
      }
    }

    throw new LoiApi({
      ma: thongTinLoi.ma || (phanHoi.status === 401 ? 'CHUA_DANG_NHAP' : 'LOI_HE_THONG'),
      thongBao:
        thongTinLoi.thongBao ||
        (laHetPhien ? 'Phiên đăng nhập đã hết hạn. Vui lòng đăng nhập lại.' : '') ||
        `Yêu cầu thất bại (HTTP ${phanHoi.status}).`,
      maHttp: phanHoi.status,
      chiTiet: thongTinLoi.chiTiet || [],
      maYeuCau: thongTinLoi.maYeuCau || phanHoi.headers.get('x-request-id') || '',
    });
  }

  return duLieuJson;
}

export const api = {
  get: (duongDan, tuyChon = {}) => goiApi(duongDan, { ...tuyChon, method: 'GET' }),
  post: (duongDan, body, tuyChon = {}) => goiApi(duongDan, { ...tuyChon, method: 'POST', body }),
  put: (duongDan, body, tuyChon = {}) => goiApi(duongDan, { ...tuyChon, method: 'PUT', body }),
  patch: (duongDan, body, tuyChon = {}) => goiApi(duongDan, { ...tuyChon, method: 'PATCH', body }),
  delete: (duongDan, tuyChon = {}) => goiApi(duongDan, { ...tuyChon, method: 'DELETE' }),
};
