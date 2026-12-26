/** Nút "Báo cáo vi phạm" ở đánh giá, dùng chung cho hồ sơ công khai và cổng gia sư. */
import { api } from './api.js';
import { layNguoiDungHienTai, moTrangDangNhap } from './giao-dien.js';
import { hienToast, nhapLyDoModal } from './thong-bao-ui.js';

const daGan = new WeakSet();

/** Bắt sự kiện ở phần tử cha nên danh sách vẽ lại vẫn bấm được, gọi nhiều lần cũng chỉ gắn một lần. */
export function ganNutBaoCaoDanhGia(khung, khiXong = null) {
  if (daGan.has(khung)) return;
  daGan.add(khung);
  khung.addEventListener('click', async (e) => {
    const nut = e.target.closest?.('.btn-bao-cao-dg');
    if (!nut || nut.disabled) return;
    const user = layNguoiDungHienTai();
    if (!user) {
      moTrangDangNhap();
      return;
    }
    if (user.vaiTro === 'QUAN_TRI') {
      hienToast('Quản trị viên ẩn đánh giá trực tiếp ở mục Kiểm duyệt đánh giá.', 'info');
      return;
    }

    const lyDo = await nhapLyDoModal({
      tieuDe: 'Báo cáo đánh giá vi phạm',
      noiDung: 'Quản trị viên sẽ xem xét. Mỗi đánh giá bạn chỉ báo cáo được một lần.',
      placeholder: 'Nêu rõ nội dung vi phạm...',
      goiY: ['Ngôn từ xúc phạm', 'Nội dung sai sự thật', 'Lộ thông tin cá nhân', 'Quảng cáo, spam'],
      nutXacNhan: 'Gửi báo cáo',
      doDaiToiThieu: 5,
    });
    if (!lyDo) return;
    nut.disabled = true;
    try {
      await api.post(`/danh-gia/${nut.dataset.id}/bao-cao`, { lyDo });
      nut.textContent = 'Đã báo cáo';
      hienToast('Đã gửi báo cáo tới quản trị viên.', 'success');
      await khiXong?.();
    } catch (err) {
      nut.disabled = err?.ma === 'DA_BAO_CAO';
      if (nut.disabled) nut.textContent = 'Đã báo cáo';
      hienToast(err.message || 'Không gửi được báo cáo.', 'danger');
    }
  });
}
