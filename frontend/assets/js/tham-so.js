/** Các mức do quản trị viên đặt (phí, hạn khiếu nại, rút tối thiểu...). Chưa tải được thì dùng mức mặc định của hệ thống. */
import { api } from './api.js';

export const thamSo = {
  phanTramPhiNenTang: 12,
  soGioGiaiNganVaKhieuNai: 24,
  soTienRutToiThieu: 100000,
  soLanDoiLichToiDa: 2,
  soGioDoiLichToiThieu: 12,
};

/** Trang cần đúng mức hiện hành thì chờ lời hứa này trước khi vẽ. */
export const choThamSo = api
  .get('/cau-hinh/tham-so')
  .then((res) => Object.assign(thamSo, res?.duLieu))
  .catch(() => thamSo);
