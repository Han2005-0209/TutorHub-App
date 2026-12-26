/** Bốn mục vận hành của trang quản trị: giao dịch và hoàn tiền, tài khoản quản trị, nhật ký, tham số hệ thống. */
import { api } from './api.js';
import { dinhDangNgayGioVn, dinhDangTienVnd } from './dinh-dang.js';
import { escapeHtml } from './giao-dien.js';
import { hienToast, nhapNhieuTruongModal } from './thong-bao-ui.js';
import { layNhanPhuongThucThanhToan, layNhanTrangThaiDonDatLich, layNhanTrangThaiThanhToan } from './trang-thai.js';

const O_MAT_KHAU = { ten: 'matKhauXacNhan', nhan: 'Mật khẩu của bạn', loai: 'password', goiY: 'Nhập lại để xác nhận' };

const TEN_HANH_DONG = {
  DOI_LICH_DON: 'Đổi lịch buổi học',
  HOAN_TIEN_THU_CONG: 'Hoàn tiền thủ công',
  TAO_QUAN_TRI_VIEN: 'Tạo quản trị viên',
  KHOA_QUAN_TRI_VIEN: 'Khóa quản trị viên',
  MO_KHOA_QUAN_TRI_VIEN: 'Mở khóa quản trị viên',
  CAP_NHAT_THAM_SO: 'Đổi tham số hệ thống',
  DUYET_HO_SO_GIA_SU: 'Duyệt hồ sơ gia sư',
  TU_CHOI_HO_SO_GIA_SU: 'Từ chối hồ sơ gia sư',
  DUYET_GIAY_TO: 'Duyệt giấy tờ',
  TU_CHOI_GIAY_TO: 'Từ chối giấy tờ',
  KHOA_TAI_KHOAN: 'Khóa tài khoản',
  MO_KHOA_TAI_KHOAN: 'Mở khóa tài khoản',
  TAO_MON_HOC: 'Thêm môn học',
  CAP_NHAT_MON_HOC: 'Sửa môn học',
  DUYET_RUT_TIEN: 'Duyệt rút tiền',
  TU_CHOI_RUT_TIEN: 'Từ chối rút tiền',
  GIAI_QUYET_KHIEU_NAI: 'Giải quyết khiếu nại',
  BO_QUA_BAO_CAO_DANH_GIA: 'Bỏ qua báo cáo đánh giá',
  AN_DANH_GIA: 'Ẩn đánh giá',
  KHOI_PHUC_DANH_GIA: 'Khôi phục đánh giá',
  TAO_MA_GIAM_GIA: 'Tạo mã giảm giá',
  CAP_NHAT_MA_GIAM_GIA: 'Sửa mã giảm giá',
  CAP_NHAT_NGAN_HANG: 'Đổi tài khoản ngân hàng',
  HUY_YEU_CAU_RUT_TIEN: 'Hủy yêu cầu rút tiền',
  GIAI_PHONG_EMAIL: 'Giải phóng email đăng ký dở',
  XAC_NHAN_MAT_KHAU_SAI: 'Nhập sai mật khẩu xác nhận',
};

const TEN_TRUONG = {
  MaDon: 'Mã đơn',
  SoTienHoan: 'Số tiền hoàn',
  SoTien: 'Số tiền',
  LyDo: 'Lý do',
  LyDoAn: 'Lý do ẩn',
  LyDoTuChoi: 'Lý do từ chối',
  KetLuan: 'Kết luận',
  HoTen: 'Họ tên',
  GiaSu: 'Gia sư',
  GhiChu: 'Ghi chú',
  Ten: 'Tên',
  TenTepGoc: 'Tệp',
  DangHoatDong: 'Đang hoạt động',
  BiAn: 'Bị ẩn',
  SoBaoCao: 'Số báo cáo',
  BatDauLuc: 'Bắt đầu',
  KetThucLuc: 'Kết thúc',
};

/** Mã chưa có tên riêng vẫn đọc được: "XOA_TEP" thành "Xoa tep". */
const tenHanhDong = (ma) => TEN_HANH_DONG[ma] || ma.charAt(0) + ma.slice(1).toLowerCase().replaceAll('_', ' ');
const badge = ({ nhan, lopBadge }) => `<span class="badge ${lopBadge}">${escapeHtml(nhan)}</span>`;
const dongTrong = (soCot, chu) => `<tr><td colspan="${soCot}" style="text-align: center; padding: 1.4rem; color: var(--th-text-muted)">${chu}</td></tr>`;

function khungBang({ tieuDe, moTa, congCu = '', cot, idBang, idTrang = '' }) {
  return `
    <div class="card" style="padding: 1.35rem">
      <div style="display: flex; align-items: center; justify-content: space-between; gap: 0.75rem; flex-wrap: wrap; margin-bottom: 0.9rem">
        <div>
          <h2 style="margin: 0; font-size: 1.08rem; font-weight: 700">${tieuDe}</h2>
          <p style="margin: 0.2rem 0 0; font-size: 0.82rem; color: var(--th-text-muted)">${moTa}</p>
        </div>
        <div style="display: flex; gap: 0.5rem; flex-wrap: wrap; align-items: center">${congCu}</div>
      </div>
      <div style="overflow-x: auto">
        <table class="th-table">
          <thead><tr>${cot.map((c) => `<th>${c}</th>`).join('')}</tr></thead>
          <tbody id="${idBang}">${dongTrong(cot.length, 'Đang tải...')}</tbody>
        </table>
      </div>
      ${idTrang ? `<div id="${idTrang}" style="display: flex; justify-content: center; gap: 0.4rem; flex-wrap: wrap; margin-top: 1rem"></div>` : ''}
    </div>`;
}

function ganLoc(ids, tai) {
  let hen;
  for (const id of ids) {
    document.getElementById(id).addEventListener('input', () => {
      clearTimeout(hen);
      hen = setTimeout(() => tai(1), 300);
    });
  }
}

// ---------- Giao dịch và hoàn tiền ----------
function mucGiaoDich(khung, phanTrang) {
  let trangHienTai = 1;
  khung.innerHTML = khungBang({
    tieuDe: 'Giao dịch học phí',
    moTa: 'Hoàn được các khoản đang tạm giữ. Đơn đang khiếu nại thì xử lý ở mục Giải quyết khiếu nại.',
    congCu: `
      <input id="gd-tim" class="form-control" style="width: 220px; height: 36px" placeholder="Mã đơn, học sinh, gia sư..." aria-label="Tìm giao dịch" />
      <select id="gd-loc" class="form-control" style="width: 190px; height: 36px; padding-block: 0" aria-label="Lọc trạng thái">
        <option value="">Mọi trạng thái</option>
        ${['DANG_GIU', 'DA_GIAI_NGAN', 'DA_HOAN', 'CHO_THANH_TOAN', 'THAT_BAI']
          .map((t) => `<option value="${t}">${layNhanTrangThaiThanhToan(t).nhan}</option>`)
          .join('')}
      </select>`,
    cot: ['Đơn', 'Học sinh', 'Gia sư', 'Số tiền', 'Trạng thái', ''],
    idBang: 'gd-bang',
    idTrang: 'gd-trang',
  });
  const bang = document.getElementById('gd-bang');
  let ds = [];

  async function tai(trang = trangHienTai) {
    trangHienTai = trang;
    const p = new URLSearchParams({ trang, kichThuocTrang: 12 });
    const tk = document.getElementById('gd-tim').value.trim();
    const loc = document.getElementById('gd-loc').value;
    if (tk) p.set('tuKhoa', tk);
    if (loc) p.set('trangThai', loc);
    try {
      const res = await api.get(`/quan-tri/giao-dich?${p}`);
      ds = res?.duLieu || [];
      phanTrang('gd-trang', res?.meta, tai);
      bang.innerHTML = ds.length
        ? ds
            .map(
              (g) => `
          <tr>
            <td><strong style="white-space: nowrap">${escapeHtml(g.maDon)}</strong><div style="font-size: 0.76rem; color: var(--th-text-muted)">${escapeHtml(g.tenMonHoc)} · ${dinhDangNgayGioVn(g.batDauLuc)}</div></td>
            <td>${escapeHtml(g.tenHocSinh)}<div style="font-size: 0.76rem; color: var(--th-text-muted)">${escapeHtml(g.emailHocSinh)}</div></td>
            <td>${escapeHtml(g.tenGiaSu)}</td>
            <td style="white-space: nowrap"><strong>${dinhDangTienVnd(g.soTien)}</strong>
              <div style="font-size: 0.76rem; color: var(--th-text-muted)">${layNhanPhuongThucThanhToan(g.phuongThuc)}</div>
              ${g.tienDaHoan > 0 ? `<div style="font-size: 0.76rem; color: #b45309">Đã hoàn ${dinhDangTienVnd(g.tienDaHoan)}</div>` : ''}</td>
            <td>${badge(layNhanTrangThaiThanhToan(g.trangThai))}<div style="font-size: 0.76rem; color: var(--th-text-muted); margin-top: 0.2rem">Đơn: ${layNhanTrangThaiDonDatLich(g.trangThaiDon).nhan}</div></td>
            <td style="text-align: right; white-space: nowrap">
              ${['DANG_GIU', 'DA_GIAI_NGAN', 'DA_HOAN'].includes(g.trangThai) ? `<a class="btn btn-ghost btn-sm" href="/pages/hoa-don.html?don=${g.donDatLichId}" target="_blank" rel="noopener">Hóa đơn</a>` : ''}
              ${g.coTheHoan ? `<button type="button" class="btn btn-danger btn-sm" data-hoan="${g.id}">Hoàn tiền</button>` : ''}
            </td>
          </tr>`
            )
            .join('')
        : dongTrong(6, 'Không có giao dịch nào khớp bộ lọc.');
    } catch (err) {
      bang.innerHTML = dongTrong(6, escapeHtml(err.message || 'Không tải được giao dịch.'));
    }
  }

  bang.addEventListener('click', async (e) => {
    const g = ds.find((x) => x.id === e.target.closest('[data-hoan]')?.dataset.hoan);
    if (!g) return;
    const xong = await nhapNhieuTruongModal({
      tieuDe: `Hoàn tiền đơn ${g.maDon}`,
      noiDung: g.coTheHoanMotPhan
        ? `Buổi học đã kết thúc. Hoàn đủ ${dinhDangTienVnd(g.soTien)} thì đơn bị hủy; hoàn một phần thì phần còn lại trả cho gia sư ngay.`
        : `Buổi học chưa kết thúc nên hoàn toàn bộ ${dinhDangTienVnd(g.soTien)} về ví học sinh và hủy đơn. Không hoàn tác được.`,
      truong: [
        { ten: 'soTien', nhan: 'Số tiền hoàn (₫)', giaTri: g.soTien.toLocaleString('vi-VN'), khoa: !g.coTheHoanMotPhan },
        { ten: 'lyDo', nhan: 'Lý do', loai: 'textarea', goiY: 'Học sinh và gia sư đều thấy lý do này' },
        O_MAT_KHAU,
      ],
      nutXacNhan: 'Hoàn tiền',
      nguyHiem: true,
      xuLy: ({ soTien, lyDo, matKhauXacNhan }) => {
        const so = Number(soTien.replace(/[.,\s₫]/g, ''));
        if (!Number.isInteger(so) || so < 1 || so > g.soTien) throw new Error(`Số tiền hoàn phải từ 1 đến ${dinhDangTienVnd(g.soTien)}.`);
        return api.post(`/quan-tri/giao-dich/${g.id}/hoan-tien`, { soTienHoan: so, lyDo, matKhauXacNhan });
      },
    });
    if (!xong) return;
    hienToast(`Đã hoàn ${dinhDangTienVnd(xong.duLieu.tienDaHoan)} cho ${g.tenHocSinh}.`, 'success');
    await tai();
  });
  ganLoc(['gd-tim', 'gd-loc'], tai);
  return tai;
}

// ---------- Tài khoản quản trị viên ----------
function mucQuanTriVien(khung) {
  khung.innerHTML = khungBang({
    tieuDe: 'Tài khoản quản trị viên',
    moTa: 'Khóa tài khoản thì người đó bị đăng xuất ngay. Bạn không tự khóa được tài khoản của mình.',
    congCu: '<button type="button" class="btn btn-primary btn-sm" id="qtv-them">Thêm quản trị viên</button>',
    cot: ['Họ tên', 'Email', 'Ngày tạo', 'Trạng thái', ''],
    idBang: 'qtv-bang',
  });
  const bang = document.getElementById('qtv-bang');
  let ds = [];

  async function tai() {
    try {
      ds = (await api.get('/quan-tri/quan-tri-vien'))?.duLieu || [];
      bang.innerHTML = ds
        .map((q) => {
          const khoa = q.trangThai === 'BI_KHOA';
          const daXoa = q.trangThai === 'DA_XOA';
          return `
          <tr>
            <td><strong>${escapeHtml(q.hoTen)}</strong>${q.laToi ? ' <span class="badge badge-info">Bạn</span>' : ''}</td>
            <td>${escapeHtml(q.email)}</td>
            <td>${dinhDangNgayGioVn(q.taoLuc)}</td>
            <td><span class="badge ${khoa ? 'badge-danger' : daXoa ? 'badge-neutral' : 'badge-success'}">${khoa ? 'Đang khóa' : daXoa ? 'Đã vô hiệu hóa' : 'Hoạt động'}</span></td>
            <td style="text-align: right">${q.laToi || daXoa ? '' : `<button type="button" class="btn ${khoa ? 'btn-secondary' : 'btn-danger'} btn-sm" data-doi="${q.id}">${khoa ? 'Mở khóa' : 'Khóa'}</button>`}</td>
          </tr>`;
        })
        .join('');
    } catch (err) {
      bang.innerHTML = dongTrong(5, escapeHtml(err.message || 'Không tải được danh sách.'));
    }
  }

  document.getElementById('qtv-them').addEventListener('click', async () => {
    const xong = await nhapNhieuTruongModal({
      tieuDe: 'Thêm quản trị viên',
      noiDung: 'Người này có toàn quyền quản trị. Hãy nhắc họ đổi mật khẩu sau lần đăng nhập đầu.',
      truong: [
        { ten: 'hoTen', nhan: 'Họ tên' },
        { ten: 'email', nhan: 'Email', loai: 'email' },
        { ten: 'matKhau', nhan: 'Mật khẩu tạm cho người mới', loai: 'password', goiY: 'Từ 8 ký tự, có cả chữ và số' },
        O_MAT_KHAU,
      ],
      nutXacNhan: 'Tạo tài khoản',
      xuLy: (v) => api.post('/quan-tri/quan-tri-vien', v),
    });
    if (!xong) return;
    hienToast(`Đã tạo quản trị viên ${xong.duLieu.hoTen}.`, 'success');
    await tai();
  });

  bang.addEventListener('click', async (e) => {
    const q = ds.find((x) => x.id === e.target.closest('[data-doi]')?.dataset.doi);
    if (!q) return;
    const khoa = q.trangThai !== 'BI_KHOA';
    const xong = await nhapNhieuTruongModal({
      tieuDe: `${khoa ? 'Khóa' : 'Mở khóa'} ${q.hoTen}`,
      noiDung: khoa ? 'Người này bị đăng xuất và không vào được trang quản trị cho tới khi được mở khóa.' : 'Người này đăng nhập và quản trị lại được như trước.',
      truong: [O_MAT_KHAU],
      nutXacNhan: khoa ? 'Khóa tài khoản' : 'Mở khóa',
      nguyHiem: khoa,
      xuLy: ({ matKhauXacNhan }) => api.post(`/quan-tri/quan-tri-vien/${q.id}/trang-thai`, { khoa, matKhauXacNhan }),
    });
    if (!xong) return;
    hienToast(`Đã ${khoa ? 'khóa' : 'mở khóa'} ${q.hoTen}.`, 'success');
    await tai();
  });
  return tai;
}

// ---------- Nhật ký kiểm toán ----------
function docGiaTri(json) {
  if (!json) return '';
  try {
    const obj = JSON.parse(json);
    if (obj === null || typeof obj !== 'object') return escapeHtml(String(obj));
    return Object.entries(obj)
      .filter(([k, v]) => v !== null && v !== '' && !(k.length > 2 && k.endsWith('Id')))
      .map(([k, v]) => {
        const chu = typeof v === 'boolean' ? (v ? 'Có' : 'Không') : typeof v === 'number' ? v.toLocaleString('vi-VN') : typeof v === 'object' ? JSON.stringify(v) : k.endsWith('Luc') ? dinhDangNgayGioVn(v) || v : v;
        return `${escapeHtml(TEN_TRUONG[k] || k)}: <strong>${escapeHtml(String(chu))}</strong>`;
      })
      .join(' · ');
  } catch {
    return escapeHtml(json);
  }
}

function mucNhatKy(khung, phanTrang) {
  let trangHienTai = 1;
  khung.innerHTML = khungBang({
    tieuDe: 'Nhật ký kiểm toán',
    moTa: 'Ghi lại các thao tác quan trọng. Chỉ xem, không sửa hay xóa được.',
    congCu: `
      <input id="nk-tim" class="form-control" style="width: 190px; height: 36px" placeholder="Người làm, nội dung..." aria-label="Tìm nhật ký" />
      <select id="nk-loc" class="form-control" style="width: 190px; height: 36px; padding-block: 0" aria-label="Lọc hành động"><option value="">Mọi hành động</option></select>
      <label style="font-size: 0.78rem">Từ <input id="nk-tu" type="date" class="form-control" style="display: inline-block; width: 145px; height: 36px" /></label>
      <label style="font-size: 0.78rem">đến <input id="nk-den" type="date" class="form-control" style="display: inline-block; width: 145px; height: 36px" /></label>`,
    cot: ['Thời gian', 'Người thực hiện', 'Hành động', 'Nội dung'],
    idBang: 'nk-bang',
    idTrang: 'nk-trang',
  });
  const bang = document.getElementById('nk-bang');
  const oLoc = document.getElementById('nk-loc');

  async function tai(trang = trangHienTai) {
    trangHienTai = trang;
    const p = new URLSearchParams({ trang, kichThuocTrang: 20 });
    for (const [ten, id] of [['tuKhoa', 'nk-tim'], ['hanhDong', 'nk-loc'], ['tuNgay', 'nk-tu'], ['denNgay', 'nk-den']]) {
      const v = document.getElementById(id).value.trim();
      if (v) p.set(ten, v);
    }
    try {
      const [res, dsHanhDong] = await Promise.all([
        api.get(`/quan-tri/nhat-ky?${p}`),
        oLoc.options.length > 1 ? null : api.get('/quan-tri/nhat-ky/hanh-dong'),
      ]);
      for (const ma of dsHanhDong?.duLieu || []) oLoc.add(new Option(tenHanhDong(ma), ma));
      phanTrang('nk-trang', res?.meta, tai);
      const ds = res?.duLieu || [];
      bang.innerHTML = ds.length
        ? ds
            .map(
              (n) => `
          <tr>
            <td style="white-space: nowrap">${dinhDangNgayGioVn(n.taoLuc)}</td>
            <td>${escapeHtml(n.tenNguoiThucHien || 'Hệ thống')}<div style="font-size: 0.76rem; color: var(--th-text-muted)">${escapeHtml(n.emailNguoiThucHien || '')}</div></td>
            <td>${escapeHtml(tenHanhDong(n.hanhDong))}</td>
            <td style="font-size: 0.82rem; overflow-wrap: anywhere">
              ${n.giaTriCuJson ? `<div style="color: var(--th-text-muted)">Trước: ${docGiaTri(n.giaTriCuJson)}</div>` : ''}
              <div>${n.giaTriCuJson ? 'Sau: ' : ''}${docGiaTri(n.giaTriMoiJson) || '—'}</div>
            </td>
          </tr>`
            )
            .join('')
        : dongTrong(4, 'Không có nhật ký nào khớp bộ lọc.');
    } catch (err) {
      bang.innerHTML = dongTrong(4, escapeHtml(err.message || 'Không tải được nhật ký.'));
    }
  }
  ganLoc(['nk-tim', 'nk-loc', 'nk-tu', 'nk-den'], tai);
  return tai;
}

// ---------- Tham số hệ thống ----------
function mucThamSo(khung) {
  khung.innerHTML = `
    <form class="card" id="ts-form" style="padding: 1.35rem; max-width: 720px">
      <h2 style="margin: 0; font-size: 1.08rem; font-weight: 700">Tham số hệ thống</h2>
      <p style="margin: 0.2rem 0 1rem; font-size: 0.82rem; color: var(--th-text-muted)">Có hiệu lực ngay sau khi lưu.</p>
      <div id="ts-ds">Đang tải...</div>
      <button type="submit" class="btn btn-primary" id="ts-luu" style="margin-top: 0.5rem" disabled>Lưu thay đổi</button>
    </form>`;
  const elDs = document.getElementById('ts-ds');
  const nutLuu = document.getElementById('ts-luu');
  let ds = [];

  const oCua = (khoa) => document.getElementById(`ts-${khoa}`);
  const dsDoi = () => ds.filter((t) => oCua(t.khoa).value !== '' && Number(oCua(t.khoa).value) !== t.giaTri);

  function ve() {
    elDs.innerHTML = ds
      .map(
        (t) => `
      <div style="display: flex; align-items: center; justify-content: space-between; gap: 1rem; flex-wrap: wrap; padding: 0.85rem 0; border-top: 1px solid #e2e8f0">
        <div style="flex: 1 1 320px">
          <label for="ts-${t.khoa}" style="font-weight: 600; font-size: 0.9rem">${escapeHtml(t.ten)}</label>
          <div style="font-size: 0.8rem; color: var(--th-text-muted)">${escapeHtml(t.moTa)} Từ ${t.toiThieu.toLocaleString('vi-VN')} đến ${t.toiDa.toLocaleString('vi-VN')} ${t.donVi}.</div>
          ${t.capNhatLuc ? `<div style="font-size: 0.76rem; color: var(--th-text-muted)">${escapeHtml(t.tenNguoiCapNhat || '')} đổi lúc ${dinhDangNgayGioVn(t.capNhatLuc)}</div>` : ''}
        </div>
        <div style="display: flex; align-items: center; gap: 0.4rem">
          <input id="ts-${t.khoa}" type="number" class="form-control" style="width: 140px" value="${t.giaTri}" min="${t.toiThieu}" max="${t.toiDa}" step="${t.khoa === 'PHI_NEN_TANG' ? '0.01' : '1'}" required />
          <span style="width: 2rem; font-size: 0.85rem">${t.donVi}</span>
        </div>
      </div>`
      )
      .join('');
    nutLuu.disabled = true;
  }

  async function tai() {
    // Đang sửa dở mà chuyển mục rồi quay lại thì giữ nguyên số đã gõ
    if (ds.length && dsDoi().length) return;
    try {
      ds = (await api.get('/quan-tri/tham-so'))?.duLieu || [];
      ve();
    } catch (err) {
      elDs.textContent = err.message || 'Không tải được tham số.';
    }
  }

  elDs.addEventListener('input', () => {
    nutLuu.disabled = dsDoi().length === 0;
  });
  document.getElementById('ts-form').addEventListener('submit', async (e) => {
    e.preventDefault();
    const doi = dsDoi();
    if (!doi.length) return;
    const xong = await nhapNhieuTruongModal({
      tieuDe: 'Lưu tham số hệ thống',
      noiDung: doi.map((t) => `${t.ten}: ${t.giaTri.toLocaleString('vi-VN')} → ${Number(oCua(t.khoa).value).toLocaleString('vi-VN')} ${t.donVi}`).join('. '),
      truong: [O_MAT_KHAU],
      nutXacNhan: 'Lưu',
      xuLy: ({ matKhauXacNhan }) =>
        api.put('/quan-tri/tham-so', { dsGiaTri: Object.fromEntries(doi.map((t) => [t.khoa, Number(oCua(t.khoa).value)])), matKhauXacNhan }),
    });
    if (!xong) return;
    ds = xong.duLieu;
    ve();
    hienToast('Đã lưu tham số, áp dụng từ bây giờ.', 'success');
  });
  return tai;
}

const MUC = { 'qt-giao-dich': mucGiaoDich, 'qt-quan-tri-vien': mucQuanTriVien, 'qt-nhat-ky': mucNhatKy, 'qt-tham-so': mucThamSo };
const hamTai = {};

/** Vẽ khung ở lần mở đầu, những lần sau chỉ tải lại dữ liệu. */
export function moMucVanHanh(tabId, phanTrang) {
  if (!MUC[tabId]) return;
  hamTai[tabId] ||= MUC[tabId](document.getElementById(tabId), phanTrang);
  hamTai[tabId]();
}
