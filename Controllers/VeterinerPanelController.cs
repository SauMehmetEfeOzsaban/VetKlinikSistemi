using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using VetKlinikSistemi.Models.Entities;
using VetKlinikSistemi.Models.ViewModels;
using VetKlinikSistemi.Services.Interfaces;

namespace VetKlinikSistemi.Controllers
{
    // Bu panele sadece Veteriner rolundeki hekimler erisebilir
    [Authorize(Roles = "Veteriner")]
    public class VeterinerPanelController : Controller
    {
        private readonly IRandevuServisi _randevuServisi;
        private readonly UserManager<Kullanici> _userManager;

        public VeterinerPanelController(IRandevuServisi randevuServisi, UserManager<Kullanici> userManager)
        {
            _randevuServisi = randevuServisi;
            _userManager = userManager;
        }

        // Hekimin kendi randevularini listeler (istege bagli durum filtresi ile)
        public async Task<IActionResult> Index(RandevuDurumu? durum = null)
        {
            var kullaniciId = _userManager.GetUserId(User)!;
            var randevular = await _randevuServisi.VeterinerRandevulariniGetirAsync(kullaniciId, durum);

            ViewBag.SeciliDurum = durum;
            return View(randevular);
        }

        // Randevu detayi ve hastanin gecmis asi/muayene kayitlari
        public async Task<IActionResult> Detay(int id)
        {
            var kullaniciId = _userManager.GetUserId(User)!;
            var randevu = await _randevuServisi.VeterinerRandevuDetayGetirAsync(id, kullaniciId);

            // Baska hekimin randevusuna erisilmeye calisilirsa 404 don
            if (randevu == null)
                return NotFound();

            return View(randevu);
        }

        // Bekliyor durumundaki randevuyu onaylar
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Onayla(int id)
        {
            var kullaniciId = _userManager.GetUserId(User)!;
            var sonuc = await _randevuServisi.RandevuOnaylaAsync(id, kullaniciId, adminMi: false);

            TempData[sonuc.Basarili ? "Basari" : "Hata"] = sonuc.Mesaj;
            return RedirectToAction(nameof(Index));
        }

        // Bekliyor durumundaki randevuyu reddeder
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Reddet(int id)
        {
            var kullaniciId = _userManager.GetUserId(User)!;
            var sonuc = await _randevuServisi.RandevuReddetAsync(id, kullaniciId, adminMi: false);

            TempData[sonuc.Basarili ? "Basari" : "Hata"] = sonuc.Mesaj;
            return RedirectToAction(nameof(Index));
        }

        // Muayene notu giris/guncelleme formunu acar
        [HttpGet]
        public async Task<IActionResult> MuayeneNotu(int id)
        {
            var kullaniciId = _userManager.GetUserId(User)!;
            var randevu = await _randevuServisi.VeterinerRandevuDetayGetirAsync(id, kullaniciId);

            if (randevu == null)
                return NotFound();

            if (randevu.Durum != RandevuDurumu.Onaylandi && randevu.Durum != RandevuDurumu.Tamamlandi)
            {
                TempData["Hata"] = "Sadece onaylanmış veya tamamlanmış randevulara muayene notu girilebilir.";
                return RedirectToAction(nameof(Index));
            }

            var model = new MuayeneNotuViewModel
            {
                RandevuId = randevu.Id,
                EvcilHayvanAd = randevu.EvcilHayvan?.Ad,
                HizmetAd = randevu.Hizmet?.Ad,
                BaslangicTarihSaati = randevu.BaslangicTarihSaati,
                MevcutDurum = randevu.Durum,
                MuayeneNotu = randevu.MuayeneNotu ?? string.Empty
            };

            return View(model);
        }

        // Muayene notunu kaydeder ve randevuyu Tamamlandi durumuna alir
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> MuayeneNotu(MuayeneNotuViewModel model)
        {
            if (!ModelState.IsValid)
                return View(model);

            var kullaniciId = _userManager.GetUserId(User)!;
            var sonuc = await _randevuServisi.MuayeneNotuKaydetAsync(model.RandevuId, kullaniciId, model.MuayeneNotu);

            if (!sonuc.Basarili)
            {
                TempData["Hata"] = sonuc.Mesaj;
                return RedirectToAction(nameof(Index));
            }

            TempData["Basari"] = sonuc.Mesaj;
            return RedirectToAction(nameof(Detay), new { id = model.RandevuId });
        }
    }
}