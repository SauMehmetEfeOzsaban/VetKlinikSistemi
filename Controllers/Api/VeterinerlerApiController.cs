using Microsoft.AspNetCore.Mvc;
using VetKlinikSistemi.Models.DTOs;
using VetKlinikSistemi.Services.Interfaces;

namespace VetKlinikSistemi.Controllers.Api
{
    // Veteriner listeleme ve uygun saat sorgulama islemleri icin REST API denetleyicisi
    [ApiController]
    [Route("api/veterinerler")]
    public class VeterinerlerApiController : ControllerBase
    {
        private readonly IVeterinerServisi _veterinerServisi;
        private readonly IRandevuServisi _randevuServisi;

        public VeterinerlerApiController(
            IVeterinerServisi veterinerServisi,
            IRandevuServisi randevuServisi)
        {
            _veterinerServisi = veterinerServisi;
            _randevuServisi = randevuServisi;
        }

        // GET: /api/veterinerler?klinikId=1&uzmanlik=Cerrahi
        // Tum veterinerleri (istege bagli klinik ve uzmanlik filtresiyle) DTO olarak doner
        [HttpGet]
        public async Task<ActionResult<List<VeterinerDto>>> TumunuGetir(
            [FromQuery] int? klinikId = null,
            [FromQuery] string? uzmanlik = null)
        {
            var veterinerler = await _veterinerServisi.TumVeterinerleriGetirAsync(klinikId);

            // LINQ ile uzmanlik adina gore filtreleme (istege bagli)
            if (!string.IsNullOrWhiteSpace(uzmanlik))
            {
                var aranan = uzmanlik.Trim();
                veterinerler = veterinerler
                    .Where(v => v.VeterinerUzmanliklar.Any(vu =>
                        vu.UzmanlikAlani != null &&
                        vu.UzmanlikAlani.Ad.Contains(aranan, StringComparison.OrdinalIgnoreCase)))
                    .ToList();
            }

            // Entity yerine sadece gerekli alanlari iceren DTO listesi olusturuyoruz
            var sonuc = veterinerler.Select(v => new VeterinerDto
            {
                Id = v.Id,
                AdSoyad = v.AdSoyad,
                Unvan = v.Unvan,
                KlinikId = v.KlinikId,
                KlinikAdi = v.Klinik?.Ad ?? "-",
                UzmanlikAlanlari = v.VeterinerUzmanliklar
                    .Where(vu => vu.UzmanlikAlani != null)
                    .Select(vu => vu.UzmanlikAlani!.Ad)
                    .ToList(),
                Hizmetler = v.VeterinerHizmetler
                    .Where(vh => vh.Hizmet != null)
                    .Select(vh => vh.Hizmet!.Ad)
                    .ToList()
            }).ToList();

            return Ok(sonuc); // 200 OK
        }

        // GET: /api/veterinerler/uygun?hizmetId=1&tarih=2026-12-05
        // Belirli bir tarihte, secilen hizmet icin musait olan hekimleri ve saatlerini doner
        [HttpGet("uygun")]
        public async Task<ActionResult<List<UygunVeterinerDto>>> UygunVeterinerleriGetir(
            [FromQuery] int hizmetId,
            [FromQuery] string? tarih)
        {
            // Parametre dogrulamasi: eksik veya hataliysa 400 Bad Request doneriz
            if (hizmetId <= 0)
            {
                return BadRequest(new { mesaj = "Geçerli bir hizmetId parametresi gereklidir." });
            }

            if (string.IsNullOrWhiteSpace(tarih) || !DateOnly.TryParse(tarih, out var secilenTarih))
            {
                return BadRequest(new { mesaj = "Tarih parametresi YYYY-AA-GG formatında olmalıdır (örnek: 2026-12-05)." });
            }

            // Ortak randevu servisini cagiriyoruz (is kurallari tek yerde)
            var uygunSlotlar = await _randevuServisi.UygunSaatleriGetirAsync(hizmetId, secilenTarih);

            // Ayni hekimin uygun saatlerini LINQ GroupBy ile tek DTO altinda topluyoruz
            var sonuc = uygunSlotlar
                .GroupBy(s => new { s.VeterinerId, s.VeterinerAdSoyad, s.Unvan })
                .Select(g => new UygunVeterinerDto
                {
                    VeterinerId = g.Key.VeterinerId,
                    VeterinerAdSoyad = g.Key.VeterinerAdSoyad,
                    Unvan = g.Key.Unvan,
                    UygunSaatler = g.Select(x => x.SaatAraligiMetni).ToList()
                })
                .ToList();

            return Ok(sonuc); // 200 OK
        }
    }
}