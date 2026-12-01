using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using VetKlinikSistemi.Models.DTOs;
using VetKlinikSistemi.Models.Entities;
using VetKlinikSistemi.Services.Interfaces;

namespace VetKlinikSistemi.Controllers.Api
{
    // REST API uzerinden randevu olusturma islemi (ortak IRandevuServisi kullanir)
    [ApiController]
    [Route("api/randevular")]
    [Authorize(Roles = "Uye,Admin")]
    public class RandevularApiController : ControllerBase
    {
        private readonly IRandevuServisi _randevuServisi;
        private readonly UserManager<Kullanici> _userManager;

        public RandevularApiController(
            IRandevuServisi randevuServisi,
            UserManager<Kullanici> userManager)
        {
            _randevuServisi = randevuServisi;
            _userManager = userManager;
        }

        // POST: /api/randevular
        // Yeni randevu olusturur; basariliysa 201 Created, cakisma/hata varsa 400 Bad Request doner
        [HttpPost]
        public async Task<ActionResult<RandevuSonucDto>> RandevuOlustur([FromBody] RandevuOlusturApiDto model)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState); // 400 Bad Request
            }

            var kullaniciId = _userManager.GetUserId(User);
            if (string.IsNullOrEmpty(kullaniciId))
            {
                return Unauthorized(new { mesaj = "Oturum bilgisi bulunamadı." }); // 401
            }

            bool adminMi = User.IsInRole("Admin");

            // MVC ve MCP ile birebir ayni servis metodunu cagiriyoruz
            var (basarili, mesaj, randevu) = await _randevuServisi.RandevuOlusturAsync(
                kullaniciId,
                adminMi,
                model.EvcilHayvanId,
                model.HizmetId,
                model.VeterinerId,
                model.BaslangicTarihSaati);

            if (!basarili || randevu == null)
            {
                // Kayit bulunamadi hatasiysa 404, is kurali/cakisma hatasiysa 400 donuyoruz
                if (mesaj.Contains("bulunamadı", StringComparison.OrdinalIgnoreCase))
                {
                    return NotFound(new { mesaj }); // 404 Not Found
                }

                return BadRequest(new { mesaj }); // 400 Bad Request
            }

            var sonucDto = new RandevuSonucDto
            {
                Id = randevu.Id,
                EvcilHayvanId = randevu.EvcilHayvanId,
                HizmetId = randevu.HizmetId,
                VeterinerId = randevu.VeterinerId,
                BaslangicTarihSaati = randevu.BaslangicTarihSaati,
                BitisTarihSaati = randevu.BitisTarihSaati,
                SureDakika = randevu.SureDakika,
                Ucret = randevu.Ucret,
                Durum = randevu.Durum.ToString(),
                Mesaj = mesaj
            };

            // Yeni kaynak olusturuldugu icin 201 Created durum kodu dondurulur
            return StatusCode(StatusCodes.Status201Created, sonucDto);
        }
    }
}