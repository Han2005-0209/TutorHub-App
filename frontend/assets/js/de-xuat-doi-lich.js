/**
 * Khối "đề xuất đổi giờ" dùng chung cho trang Học sinh và trang Gia sư.
 * Giờ học chỉ thay đổi khi bên kia bấm Đồng ý; quá hạn thì giữ nguyên giờ cũ.
 */
import { api } from './api.js';
import { dinhDangNgayGioVn } from './dinh-dang.js';
import { escapeHtml } from './giao-dien.js';
import { nhapLyDoModal } from './thong-bao-ui.js';

export function htmlDeXuatDoiLich(don, doiTacId, tenDoiTac) {
  const dx = don.deXuatDoiLich;
  if (!dx) return '';
  const canPhanHoi = dx.nguoiDeXuatId === doiTacId;
  const ten = escapeHtml(tenDoiTac);
  return `
    <div style="margin-top: 0.45rem; padding: 0.6rem 0.75rem; border-radius: 10px; background: #eff6ff; border: 1px solid #bfdbfe; font-size: 0.79rem; color: #1e3a8a">
      <div><strong>${canPhanHoi ? `${ten} muốn đổi giờ` : `Đang chờ ${ten} đồng ý đổi giờ`}</strong>
        sang <strong>${dinhDangNgayGioVn(dx.batDauLucMoi)}</strong></div>
      ${dx.lyDo ? `<div style="margin-top: 0.2rem">Lý do: ${escapeHtml(dx.lyDo)}</div>` : ''}
      <div style="margin-top: 0.2rem; color: #475569">Hạn phản hồi: ${dinhDangNgayGioVn(dx.hetHanLuc)}. Chưa đồng ý thì giữ nguyên giờ cũ.</div>
      <div style="margin-top: 0.45rem; display: flex; gap: 0.45rem; flex-wrap: wrap">
        ${
          canPhanHoi
            ? `<button type="button" class="btn btn-primary btn-sm" data-doi-lich="dong-y" data-don-id="${don.id}">Đồng ý giờ mới</button>
               <button type="button" class="btn btn-secondary btn-sm" data-doi-lich="tu-choi" data-don-id="${don.id}">Giữ giờ cũ</button>`
            : `<button type="button" class="btn btn-secondary btn-sm" data-doi-lich="rut-lai" data-don-id="${don.id}">Rút lại đề xuất</button>`
        }
      </div>
    </div>`;
}

export function ganSuKienDeXuatDoiLich(khung, { thongBao, taiLai }) {
  khung.querySelectorAll('[data-doi-lich]').forEach((btn) => {
    btn.addEventListener('click', async () => {
      const { doiLich: hanhDong, donId } = btn.dataset;
      let duongDan = `/don-dat-lich/${donId}/doi-lich/phan-hoi`;
      let noiDung = { dongY: true };
      let ketQua = 'Đã đồng ý, buổi học chuyển sang giờ mới.';
      if (hanhDong === 'tu-choi') {
        const lyDo = await nhapLyDoModal({
          tieuDe: 'Giữ nguyên giờ cũ',
          noiDung: 'Bên kia sẽ nhận được thông báo rằng bạn không đồng ý đổi giờ.',
          placeholder: 'Nhập lý do...',
          macDinh: 'Mình không sắp xếp được giờ mới',
          goiY: ['Mình không sắp xếp được giờ mới', 'Vui lòng đề xuất khung giờ khác'],
          batBuoc: true,
          doDaiToiThieu: 3,
          nutXacNhan: 'Giữ giờ cũ',
        });
        if (!lyDo) return;
        noiDung = { dongY: false, lyDo: lyDo.trim() };
        ketQua = 'Đã từ chối, buổi học giữ nguyên giờ cũ.';
      } else if (hanhDong === 'rut-lai') {
        duongDan = `/don-dat-lich/${donId}/doi-lich/rut-lai`;
        noiDung = {};
        ketQua = 'Đã rút lại đề xuất đổi giờ.';
      }
      btn.disabled = true;
      try {
        await api.post(duongDan, noiDung);
        thongBao(ketQua, 'success');
      } catch (err) {
        thongBao(err.message, 'danger');
      }
      await taiLai();
    });
  });
}
