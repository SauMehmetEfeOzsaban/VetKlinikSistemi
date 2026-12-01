using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using VetKlinikSistemi.Models.DTOs;
using VetKlinikSistemi.Services.Interfaces;

namespace VetKlinikSistemi.Controllers.Api
{
    // Sadece Admin rolunun erisebilecegi raporlama REST API denetleyicisi
    [ApiController]
    [Route("api/raporlar")]
    [Authorize(Roles = "Admin")]
    public class RaporlarApiController : ControllerBase
    {
        private readonly IRaporServisi _raporServisi;

        public RaporlarApiController(IRaporServisi raporServisi)
        {
            _raporServisi = raporServisi;
        }

        // GET: /api/raporlar/hizmet-ciro?baslangic=2026-11-01&bitis=2026-12-31
        // Hizmet turune gore randevu sayisi ve ciro raporunu DTO listesi olarak doner
        [HttpGet("hizmet-ciro")]
        public async Task<ActionResult<List<HizmetCiroRaporDto>>> HizmetCiroRaporu(
            [FromQuery] DateTime? baslangic = null,
            [FromQuery] DateTime? bitis = null)
        {
            // Tarih araligi ters verilmisse 400 Bad Request donuyoruz
            if (baslangic.HasValue && bitis.HasValue && baslangic.Value.Date > bitis.Value.Date)
            {
                return BadRequest(new { mesaj = "Başlangıç tarihi bitiş tarihinden büyük olamaz." });
            }

            var rapor = await _raporServisi.HizmetCiroRaporuGetirAsync(baslangic, bitis);
            return Ok(rapor); // 200 OK
        }
    }
}