using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using VetKlinikSistemi.Data;
using VetKlinikSistemi.Models.Entities;
using VetKlinikSistemi.Models.ViewModels;
using VetKlinikSistemi.Services.Interfaces;

namespace VetKlinikSistemi.Controllers
{
    // Bu controller'a sadece giris yapmis "Uye" ve "Admin" rolundekiler girebilir.
    // Giris yapmayan biri girmeye calisirsa otomatik giris sayfasina atilir.
    [Authorize(Roles = "Uye,Admin")]
    public class RandevularController : Controller
    {
        // Is kurallarini (cakisma kontrolu, kaydetme, onay/red vb.) yapacak servis
        private readonly IRandevuServisi _randevuServisi;
        // Formdaki acilir listeleri (dropdown) doldurmak icin veritabani baglantisi
        private readonly UygulamaDbContext _context;
        // Oturum acan kullanicinin kimligini (Id) bulmak icin Identity sinifi
        private readonly UserManager<Kullanici> _userManager;

        // Constructor: Program.cs'te tanimladigimiz servisler buraya otomatik gelir
        public RandevularController(
            IRandevuServisi randevuServisi,
            UygulamaDbContext context,
            UserManager<Kullanici> userManager)
        {
            _randevuServisi = randevuServisi;
            _context = context;
            _userManager = userManager;
        }

        // O an sisteme giris yapmis kullanicinin ID'sini dondurur (yoksa bos metin)
        private string GirisYapanKullaniciId() => _userManager.GetUserId(User) ?? string.Empty;

        // Giris yapan kisi Admin mi degil mi onu true/false olarak dondurur
        private bool AdminMi() => User.IsInRole("Admin");

        // Randevularin listelendigi ana sayfa (GET: /Randevular)
        // Istege bagli olarak durum filtresi (Bekliyor, Onaylandi vb.) alabilir
        public async Task<IActionResult> Index(RandevuDurumu? durum = null)
        {
            // Uye ise sadece kendi hayvanlarinin randevularini, Admin ise hepsini getirir
            var randevular = await _randevuServisi.KullaniciRandevulariniGetirAsync(
                GirisYapanKullaniciId(), AdminMi(), durum);

            // Ekranda hangi filtrenin secili oldugunu gostermek icin ViewBag'e atiyoruz
            ViewBag.SeciliDurum = durum;

            // Gelen listeyi Index.cshtml sayfasina gonder
            return View(randevular);
        }

        // Tek bir randevunun ayrintilarini gosteren sayfa (GET: /Randevular/Detay/5)
        public async Task<IActionResult> Detay(int id)
        {
            // Servis icinde IDOR kontrolu var: Baskasinin randevusuna bakmaya calisirsa null doner
            var randevu = await _randevuServisi.DetayGetirAsync(
                id, GirisYapanKullaniciId(), AdminMi());

            // Randevu yoksa veya kullanicinin yetkisi yetmiyorsa 404 sayfasi don
            if (randevu == null)
                return NotFound();

            return View(randevu);
        }

        // Yeni randevu alma formunu acan metot (GET: /Randevular/Olustur)
        public async Task<IActionResult> Olustur()
        {
            // Sayfadaki Evcil Hayvan ve Klinik acilir listelerini doldur
            await FormListeleriniDoldurAsync();

            // Form acildiginda tarih kutusu varsayilan olarak yarin secili gelsin
            var model = new RandevuFormViewModel
            {
                Tarih = DateOnly.FromDateTime(DateTime.Today.AddDays(1))
            };

            return View(model);
        }

        // Yeni randevu formunda "Randevu Olustur" butonuna basilinca calisir (POST)
        [HttpPost]
        [ValidateAntiForgeryToken] // Formun bizim sitemizden gonderildigini dogrular (CSRF korumasi)
        public async Task<IActionResult> Olustur(RandevuFormViewModel model)
        {
            // Zorunlu alanlardan biri bos veya hatali geldiyse formu hata mesajlariyla geri ac
            if (!ModelState.IsValid)
            {
                await FormListeleriniDoldurAsync();
                return View(model);
            }

            // Formdan gelen "10:30" gibi metni saat tipine (TimeSpan) cevirmeye calis
            if (!TimeSpan.TryParse(model.BaslangicSaati, out var saat))
            {
                ModelState.AddModelError("BaslangicSaati", "Geçerli bir saat seçiniz.");
                await FormListeleriniDoldurAsync();
                return View(model);
            }

            // Secilen tarih ile saati birlestirip tek bir DateTime yap
            var baslangicTarihSaati = model.Tarih.ToDateTime(TimeOnly.FromTimeSpan(saat));

            // Servisi cagir: Cakisma, musaitlik, gecmis tarih gibi tum kurallar orada kontrol edilir
            var sonuc = await _randevuServisi.RandevuOlusturAsync(
                GirisYapanKullaniciId(),
                AdminMi(),
                model.EvcilHayvanId,
                model.HizmetId,
                model.VeterinerId,
                baslangicTarihSaati);

            // Eger cakisma veya baska bir kural hatasi olduysa sebebini ekranda goster
            if (!sonuc.Basarili)
            {
                ModelState.AddModelError(string.Empty, sonuc.Mesaj);
                await FormListeleriniDoldurAsync();
                return View(model);
            }

            // Basariliysa ustte yesil bildirim cikmasi icin TempData'ya mesaj yaz ve listeye don
            TempData["Basari"] = sonuc.Mesaj;
            return RedirectToAction(nameof(Index));
        }

        // Bekliyor durumundaki randevuyu duzenleme formunu acar (GET: /Randevular/Duzenle/5)
        public async Task<IActionResult> Duzenle(int id)
        {
            // IDOR korumali sekilde randevuyu cek
            var randevu = await _randevuServisi.DetayGetirAsync(
                id, GirisYapanKullaniciId(), AdminMi());

            if (randevu == null)
                return NotFound();

            // Sadece "Bekliyor" durumundaki randevular duzenlenebilir, digerlerinde uyari ver
            if (randevu.Durum != RandevuDurumu.Bekliyor)
            {
                TempData["Hata"] = "Sadece 'Bekliyor' durumundaki randevular düzenlenebilir.";
                return RedirectToAction(nameof(Index));
            }

            // Acilir listeleri doldur
            await FormListeleriniDoldurAsync();

            // Veritabanindaki mevcut randevu bilgilerini form modeline aktar ki kutular dolu gelsin
            var model = new RandevuFormViewModel
            {
                Id = randevu.Id,
                EvcilHayvanId = randevu.EvcilHayvanId,
                KlinikId = randevu.KlinikId,
                HizmetId = randevu.HizmetId,
                VeterinerId = randevu.VeterinerId,
                Tarih = DateOnly.FromDateTime(randevu.BaslangicTarihSaati),
                BaslangicSaati = randevu.BaslangicTarihSaati.ToString("HH:mm")
            };

            return View(model);
        }

        // Duzenleme formunda "Degisiklikleri Kaydet" butonuna basilinca calisir (POST)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Duzenle(int id, RandevuFormViewModel model)
        {
            // Adresteki id ile formdan gelen gizli id uyusmuyorsa gecersiz istek don
            if (id != model.Id)
                return BadRequest();

            // Sunucu tarafi dogrulama (ModelState) hataliysa formu geri goster
            if (!ModelState.IsValid)
            {
                await FormListeleriniDoldurAsync();
                return View(model);
            }

            // Saat metnini TimeSpan'a cevir
            if (!TimeSpan.TryParse(model.BaslangicSaati, out var saat))
            {
                ModelState.AddModelError("BaslangicSaati", "Geçerli bir saat seçiniz.");
                await FormListeleriniDoldurAsync();
                return View(model);
            }

            var baslangicTarihSaati = model.Tarih.ToDateTime(TimeOnly.FromTimeSpan(saat));

            // Servis uzerinden guncelle (kendi eski saatiyle cakismamasi icin id'yi de gonderiyoruz)
            var sonuc = await _randevuServisi.RandevuGuncelleAsync(
                GirisYapanKullaniciId(),
                AdminMi(),
                id,
                model.EvcilHayvanId,
                model.HizmetId,
                model.VeterinerId,
                baslangicTarihSaati);

            // Hata varsa kullaniciya goster
            if (!sonuc.Basarili)
            {
                ModelState.AddModelError(string.Empty, sonuc.Mesaj);
                await FormListeleriniDoldurAsync();
                return View(model);
            }

            TempData["Basari"] = sonuc.Mesaj;
            return RedirectToAction(nameof(Index));
        }

        // Randevuyu silmeden sadece durumunu "IptalEdildi" yapar (POST)
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> IptalEt(int id)
        {
            var sonuc = await _randevuServisi.RandevuIptalEtAsync(
                id, GirisYapanKullaniciId(), AdminMi());

            // Sonuca gore yesil veya kirmizi bildirim mesaji ayarla
            if (sonuc.Basarili)
                TempData["Basari"] = sonuc.Mesaj;
            else
                TempData["Hata"] = sonuc.Mesaj;

            return RedirectToAction(nameof(Index));
        }

        // Sadece Admin'in Bekliyor durumundaki bir randevuyu onaylamasi icin (POST)
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Onayla(int id)
        {
            var sonuc = await _randevuServisi.RandevuOnaylaAsync(
                id, GirisYapanKullaniciId(), adminMi: true);

            // Basariliysa yesil, degilse kirmizi uyari mesaji goster
            TempData[sonuc.Basarili ? "Basari" : "Hata"] = sonuc.Mesaj;
            return RedirectToAction(nameof(Index));
        }

        // Sadece Admin'in Bekliyor durumundaki bir randevuyu reddetmesi icin (POST)
        [HttpPost]
        [ValidateAntiForgeryToken]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Reddet(int id)
        {
            var sonuc = await _randevuServisi.RandevuReddetAsync(
                id, GirisYapanKullaniciId(), adminMi: true);

            TempData[sonuc.Basarili ? "Basari" : "Hata"] = sonuc.Mesaj;
            return RedirectToAction(nameof(Index));
        }

        // Randevu silme onay ekranini acar (GET: /Randevular/Sil/5)
        public async Task<IActionResult> Sil(int id)
        {
            // Baskasinin randevusunu silmeye calisirsa null doner (IDOR korumasi)
            var randevu = await _randevuServisi.DetayGetirAsync(
                id, GirisYapanKullaniciId(), AdminMi());

            if (randevu == null)
                return NotFound();

            return View(randevu);
        }

        // "Evet, Sil" butonuna basilinca randevuyu veritabanindan tamamen siler (POST)
        [HttpPost, ActionName("Sil")] // URL'de /Randevular/Sil olarak cagrilabilmesi icin
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SilOnay(int id)
        {
            var sonuc = await _randevuServisi.RandevuSilAsync(
                id, GirisYapanKullaniciId(), AdminMi());

            if (sonuc.Basarili)
                TempData["Basari"] = sonuc.Mesaj;
            else
                TempData["Hata"] = sonuc.Mesaj;

            return RedirectToAction(nameof(Index));
        }

        // AJAX: Formda klinik secilince sayfa yenilenmeden o klinigin hizmetlerini JSON olarak getirir
        [HttpGet]
        public async Task<IActionResult> KlinigeGoreHizmetler(int klinikId)
        {
            var hizmetler = await _context.Hizmetler
                .Where(h => h.KlinikId == klinikId) // Sadece secilen klinige ait hizmetler
                .OrderBy(h => h.Ad)                 // Alfabetik sirala
                .Select(h => new                    // Sadece ekranda lazim olan alanlari sec
                {
                    id = h.Id,
                    ad = h.Ad,
                    sureDakika = h.SureDakika,
                    ucret = h.Ucret
                })
                .ToListAsync();

            return Json(hizmetler);
        }

        // AJAX: Hizmet ve tarih secilince o gun bos olan veteriner ve saatleri JSON olarak getirir
        [HttpGet]
        public async Task<IActionResult> UygunSaatler(int hizmetId, string tarih, int? haricRandevuId = null)
        {
            // Tarih metni duzgun degilse 400 BadRequest don
            if (!DateOnly.TryParse(tarih, out var secilenTarih))
                return BadRequest("Geçersiz tarih formatı.");

            // Servis uzerinden bos saat dilimlerini hesapla
            var slotlar = await _randevuServisi.UygunSaatleriGetirAsync(hizmetId, secilenTarih, haricRandevuId);

            // JavaScript tarafinin kolayca okuyabilecegi JSON formatina cevir
            var sonuc = slotlar.Select(s => new
            {
                veterinerId = s.VeterinerId,
                veterinerAdSoyad = string.IsNullOrWhiteSpace(s.Unvan)
                    ? s.VeterinerAdSoyad
                    : $"{s.Unvan} {s.VeterinerAdSoyad}",
                baslangicSaati = s.BaslangicSaati.ToString(@"hh\:mm"),
                saatAraligi = s.SaatAraligiMetni
            });

            return Json(sonuc);
        }

        // Yardimci metot: Olustur ve Duzenle sayfalarindaki Evcil Hayvan ve Klinik listelerini ViewBag'e koyar
        private async Task FormListeleriniDoldurAsync()
        {
            var kullaniciId = GirisYapanKullaniciId();
            var adminMi = AdminMi();

            // Admin tum hayvanlari gorebilir, uye ise sadece kendi hayvanlarini secebilir
            var hayvanSorgusu = _context.EvcilHayvanlar.AsQueryable();
            if (!adminMi)
            {
                hayvanSorgusu = hayvanSorgusu.Where(e => e.SahipId == kullaniciId);
            }

            // Dropdown'da "Pamuk (Kedi)" seklinde gozukmesi icin hazirla
            var hayvanlar = await hayvanSorgusu
                .OrderBy(e => e.Ad)
                .Select(e => new { e.Id, GorunenAd = $"{e.Ad} ({e.Tur})" })
                .ToListAsync();

            var klinikler = await _context.Klinikler
                .OrderBy(k => k.Ad)
                .ToListAsync();

            // View tarafinda asp-items ile kullanilmak uzere ViewBag'e at
            ViewBag.EvcilHayvanlar = new SelectList(hayvanlar, "Id", "GorunenAd");
            ViewBag.Klinikler = new SelectList(klinikler, "Id", "Ad");
        }
    }
}