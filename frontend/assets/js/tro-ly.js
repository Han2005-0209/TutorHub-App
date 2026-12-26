/** Trợ lý hỏi đáp: cửa sổ nhỏ ở góc màn hình và phần gọi API dùng chung với hộp tìm gia sư ở trang chủ. */
import { api } from './api.js';
import { dinhDangTienVnd } from './dinh-dang.js';
import { escapeHtml, layAnhGiaSu } from './giao-dien.js';
import { icons } from './icons.js';

let tieuChiTruoc = null;

/** Gửi câu hỏi kèm tiêu chí của câu trước để hỏi nối được ("dưới 200k thôi"). */
export async function hoiTroLy(noiDung) {
  const res = await api.post('/chatbot/tin-nhan', { noiDung, tieuChiTruoc });
  tieuChiTruoc = res.duLieu.tieuChi;
  return res.duLieu;
}

export function quenTieuChi() {
  tieuChiTruoc = null;
}

const CAU_CHAO = {
  traLoi: 'Chào bạn! Mình giúp tìm gia sư và giải đáp cách dùng TutorHub. Bạn cần gì?',
  cauHoiGoiY: ['Tìm gia sư Toán học trực tuyến', 'Hủy buổi học có được hoàn tiền không?', 'Nạp tiền vào ví thế nào?'],
  dsGiaSu: [],
  dsLienKet: [],
};

const CSS = `
.tro-ly-nut { position: fixed; right: 20px; bottom: 20px; z-index: 900; width: 54px; height: 54px; border: 0; border-radius: 50%; background: #1d4ed8; color: #fff; cursor: pointer; display: grid; place-items: center; box-shadow: 0 8px 22px rgba(15, 23, 42, 0.28); }
.tro-ly-hop { position: fixed; right: 20px; bottom: 84px; z-index: 970; width: 370px; height: min(560px, calc(100vh - 110px)); display: flex; flex-direction: column; background: #fff; border: 1px solid #e2e8f0; border-radius: 16px; box-shadow: 0 18px 48px rgba(15, 23, 42, 0.24); overflow: hidden; }
.tro-ly-hop[hidden], .tro-ly-nut[hidden], body:has(.studio-nav-btn[data-tab='tab-tin-nhan'].active) .tro-ly-nut { display: none; }
.tro-ly-dau { display: flex; align-items: center; justify-content: space-between; padding: 0.7rem 0.9rem; background: #1d4ed8; color: #fff; }
.tro-ly-dau strong { font-size: 0.95rem; }
.tro-ly-dau button { background: none; border: 0; color: inherit; cursor: pointer; padding: 0.3rem; display: grid; }
.tro-ly-ds { flex: 1; overflow-y: auto; padding: 0.9rem; display: flex; flex-direction: column; gap: 0.6rem; font-size: 0.88rem; line-height: 1.5; }
.tro-ly-tin { max-width: 88%; padding: 0.55rem 0.8rem; border-radius: 12px; background: #f1f5f9; color: #1e293b; align-self: flex-start; overflow-wrap: anywhere; }
.tro-ly-tin.cua-toi { align-self: flex-end; background: #1d4ed8; color: #fff; }
.tro-ly-gs { display: flex; gap: 0.6rem; align-items: center; padding: 0.5rem; border: 1px solid #e2e8f0; border-radius: 12px; color: inherit; text-decoration: none; }
.tro-ly-gs:hover { border-color: #93c5fd; }
.tro-ly-gs img { width: 42px; height: 42px; border-radius: 50%; object-fit: cover; flex-shrink: 0; }
.tro-ly-gs small { display: block; color: #64748b; font-size: 0.78rem; }
.tro-ly-chon { display: flex; flex-wrap: wrap; gap: 0.4rem; }
.tro-ly-chon > * { font: inherit; font-size: 0.8rem; padding: 0.3rem 0.65rem; border: 1px solid #bfdbfe; border-radius: 999px; background: #eff6ff; color: #1d4ed8; cursor: pointer; text-decoration: none; }
.tro-ly-chon > a { background: #1d4ed8; color: #fff; }
.tro-ly-form { display: flex; gap: 0.4rem; padding: 0.65rem; border-top: 1px solid #e2e8f0; }
.tro-ly-form input { flex: 1; min-width: 0; font: inherit; font-size: 0.9rem; padding: 0.5rem 0.75rem; border: 1px solid #cbd5e1; border-radius: 10px; }
.tro-ly-form button { border: 0; border-radius: 10px; width: 42px; background: #1d4ed8; color: #fff; cursor: pointer; display: grid; place-items: center; }
.tro-ly-form button:disabled { opacity: 0.5; }
@media (max-width: 768px) {
  .tro-ly-nut { right: 14px; bottom: calc(74px + env(safe-area-inset-bottom, 0px)); width: 48px; height: 48px; }
  .tro-ly-hop { inset: 0; width: auto; height: auto; border-radius: 0; border: 0; }
}`;

function theGiaSu(gs) {
  return `
    <a class="tro-ly-gs" href="/pages/ho-so-gia-su.html?id=${gs.id}">
      <img src="${escapeHtml(layAnhGiaSu(gs))}" alt="" loading="lazy" />
      <span><strong>${escapeHtml(gs.hoTen)}</strong>
        <small>${escapeHtml(gs.khuVuc || '')}</small>
        <small>Từ ${dinhDangTienVnd(gs.giaThapNhat)}/giờ${gs.soLuotDanhGia > 0 ? ` · ${gs.diemDanhGiaTrungBinh} ★` : ''}</small></span>
    </a>`;
}

export function ganTroLy() {
  if (document.getElementById('tro-ly-hop')) return;
  const style = document.createElement('style');
  style.textContent = CSS;
  document.head.append(style);
  document.body.insertAdjacentHTML(
    'beforeend',
    `<button type="button" class="tro-ly-nut" id="tro-ly-nut" aria-label="Mở trợ lý hỏi đáp" title="Trợ lý hỏi đáp">${icons.messageCircle(24)}</button>
     <section class="tro-ly-hop" id="tro-ly-hop" role="dialog" aria-label="Trợ lý hỏi đáp" hidden>
       <div class="tro-ly-dau"><strong>Trợ lý TutorHub</strong><button type="button" id="tro-ly-dong" aria-label="Đóng trợ lý">${icons.x(18)}</button></div>
       <div class="tro-ly-ds" id="tro-ly-ds" aria-live="polite"></div>
       <form class="tro-ly-form" id="tro-ly-form">
         <input id="tro-ly-o" maxlength="500" autocomplete="off" placeholder="Nhập câu hỏi..." aria-label="Câu hỏi" />
         <button type="submit" aria-label="Gửi">${icons.send(18)}</button>
       </form>
     </section>`
  );
  const nut = document.getElementById('tro-ly-nut');
  const hop = document.getElementById('tro-ly-hop');
  const dsTin = document.getElementById('tro-ly-ds');
  const form = document.getElementById('tro-ly-form');
  const o = document.getElementById('tro-ly-o');
  let dangHoi = false;

  const themTin = (chu, cuaToi = false) => {
    const el = document.createElement('div');
    el.className = `tro-ly-tin${cuaToi ? ' cua-toi' : ''}`;
    el.textContent = chu;
    dsTin.append(el);
    return el;
  };

  function hienTraLoi(kq) {
    dsTin.querySelectorAll('.tro-ly-chon button').forEach((b) => b.remove());
    const tin = themTin(kq.traLoi);
    dsTin.insertAdjacentHTML('beforeend', kq.dsGiaSu.map(theGiaSu).join(''));
    if (kq.dsLienKet.length || kq.cauHoiGoiY.length) {
      dsTin.insertAdjacentHTML(
        'beforeend',
        `<div class="tro-ly-chon">${kq.dsLienKet.map((l) => `<a href="${escapeHtml(l.duongDan)}">${escapeHtml(l.nhan)}</a>`).join('')}${kq.cauHoiGoiY
          .map((c) => `<button type="button">${escapeHtml(c)}</button>`)
          .join('')}</div>`
      );
    }
    // Cuộn tới đầu câu trả lời để đọc từ trên xuống
    dsTin.scrollTop = tin.offsetTop - dsTin.offsetTop - 60;
  }

  async function gui(cau) {
    if (!cau || dangHoi) return;
    dangHoi = true;
    form.querySelector('button').disabled = true;
    themTin(cau, true);
    o.value = '';
    const cho = themTin('Đang trả lời...');
    dsTin.scrollTop = dsTin.scrollHeight;
    try {
      const kq = await hoiTroLy(cau);
      cho.remove();
      hienTraLoi(kq);
    } catch (err) {
      cho.textContent = err.message || 'Chưa trả lời được, bạn thử lại nhé.';
    } finally {
      dangHoi = false;
      form.querySelector('button').disabled = false;
    }
  }

  const dong = () => {
    hop.hidden = true;
    nut.hidden = false;
    nut.focus();
  };
  nut.addEventListener('click', () => {
    hop.hidden = false;
    nut.hidden = true;
    if (!dsTin.childElementCount) hienTraLoi(CAU_CHAO);
    o.focus();
  });
  document.getElementById('tro-ly-dong').addEventListener('click', dong);
  hop.addEventListener('keydown', (e) => {
    if (e.key === 'Escape') dong();
  });
  form.addEventListener('submit', (e) => {
    e.preventDefault();
    gui(o.value.trim());
  });
  dsTin.addEventListener('click', (e) => {
    const goiY = e.target.closest('.tro-ly-chon button');
    if (goiY) gui(goiY.textContent);
  });
}
