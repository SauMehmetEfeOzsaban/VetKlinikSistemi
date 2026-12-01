using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using VetKlinikSistemi.Models.DTOs;
using VetKlinikSistemi.Models.Entities;
using VetKlinikSistemi.Services.Interfaces;

namespace VetKlinikSistemi.Controllers.Api
{
    // Evcil hayvanlarin asi gecmisi ve yaklasan asilari icin yetkilendirmeli REST API
    [ApiController]
    [Route("api/evcil-hayvanlar")]
    [Authorize]
    public class EvcilHayvanlarApiController : ControllerBase
    {
        private readonly IAsiKaydiServisi _asiKaydiServisi;
        private readonly IEvcilHayvanServisi _evcilHayvanServisi;
        private readonly UserManager<Kullanici> _userManager;

        public EvcilHayvanlarApiController(
            IAsiKaydiServisi asiKaydiServisi,
            IEvcilHayvanServisi evcilHayvanServisi,
            UserManager<Kullanici> userManager)
        {
            _asiKaydiServisi = asiKaydiServisi;
            _evcilHayvanServisi = evcilHayvanServisi;
            _userManager = userManager;
        }

        // GET: /api/evcil-hayvanlar/{hayvanId}/asilar
        // Hayvanin gecmis ve yaklasan asilarini IDOR kontrolu yaparak DTO olarak doner
        [HttpGet("{hayvanId:int}/asilar")]
        public async Task<ActionResult<EvcilHayvanAsiRaporDto>> HayvanAsilariniGetir(int hayvanId)
        {
            var kullaniciId = _userManager.GetUserId(User);
            if (string.IsNullOrEmpty(kullaniciId))
            {
                return Unauthorized(new { mesaj = "Oturum bilgisi bulunamadı." }); // 401
            }

            // Admin ve Veteriner tum hayvanlarin asilarini gorebilir; Uye sadece kendi hayvanini gorur
            bool tumunuGorebilirMi = User.IsInRole("Admin") || User.IsInRole("Veteriner");

            var (asilar, hayvanBulunamadi, yetkisizMi) = await _asiKaydiServisi
                .HayvaninAsilariniGetirAsync(hayvanId, kullaniciId, tumunuGorebilirMi);

            if (hayvanBulunamadi)
            {
                return NotFound(new { mesaj = "Belirtilen evcil hayvan bulunamadı." }); // 404
            }

            if (yetkisizMi)
            {
                return Forbid(); // 403 Forbidden (IDOR engeli)
            }

            // Hayvanin temel bilgilerini DTO'ya koymak icin cekiyoruz
            var (hayvan, _) = await _evcilHayvanServisi.DetayGetirAsync(hayvanId, kullaniciId, tumunuGorebilirMi);
            var bugun = DateTime.Today;

            var rapor = new EvcilHayvanAsiRaporDto
            {
                EvcilHayvanId = hayvanId,
                EvcilHayvanAdi = hayvan?.Ad ?? string.Empty,
                Tur = hayvan?.Tur ?? string.Empty,
                Irk = hayvan?.Irk ?? string.Empty,
                GecmisAsilar = asilar
                    .OrderByDescending(a => a.YapildigiTarih)
                    .Select(a => new AsiKaydiDto
                    {
                        Id = a.Id,
                        AsiAdi = a.AsiAdi,
                        YapildigiTarih = a.YapildigiTarih,
                        SonrakiDozTarihi = a.SonrakiDozTarihi
                    })
                    .ToList(),
                YaklasanAsilar = asilar
                    .Where(a => a.SonrakiDozTarihi.HasValue && a.SonrakiDozTarihi.Value.Date >= bugun)
                    .OrderBy(a => a.SonrakiDozTarihi)
                    .Select(a => new AsiKaydiDto
                    {
                        Id = a.Id,
                        AsiAdi = a.AsiAdi,
                        YapildigiTarih = a.YapildigiTarih,
                        SonrakiDozTarihi = a.SonrakiDozTarihi
                    })
                    .ToList()
            };

            return Ok(rapor); // 200 OK
        }
    }
}