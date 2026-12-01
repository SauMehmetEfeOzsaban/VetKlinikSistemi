using Microsoft.EntityFrameworkCore;
using VetKlinikSistemi.Data;
using VetKlinikSistemi.Models.DTOs;
using VetKlinikSistemi.Models.Entities;
using VetKlinikSistemi.Services.Interfaces;

namespace VetKlinikSistemi.Services.Implementations
{
    // Veritabanindan LINQ sorgulari ile raporlama verilerini ureten servis sinifi
    public class RaporServisi : IRaporServisi
    {
        private readonly UygulamaDbContext _db;

        public RaporServisi(UygulamaDbContext db)
        {
            _db = db;
        }

        // Hizmet bazinda toplam randevu sayisi, onayli/tamamlanan sayisi ve ciroyu hesaplar
        public async Task<List<HizmetCiroRaporDto>> HizmetCiroRaporuGetirAsync(
            DateTime? baslangicTarihi = null,
            DateTime? bitisTarihi = null)
        {
            // Randevulari hizmet ve klinik bilgileriyle birlikte sorguya hazirliyoruz
            var sorgu = _db.Randevular
                .AsNoTracking()
                .Include(r => r.Hizmet)
                    .ThenInclude(h => h!.Klinik)
                .AsQueryable();

            // Istege bagli baslangic tarihi filtresi
            if (baslangicTarihi.HasValue)
            {
                var baslangic = baslangicTarihi.Value.Date;
                sorgu = sorgu.Where(r => r.BaslangicTarihSaati >= baslangic);
            }

            // Istege bagli bitis tarihi filtresi (gunun sonuna kadar dahil edilir)
            if (bitisTarihi.HasValue)
            {
                var bitis = bitisTarihi.Value.Date.AddDays(1);
                sorgu = sorgu.Where(r => r.BaslangicTarihSaati < bitis);
            }

            // LINQ GroupBy ile hizmetlere gore gruplayip DTO listesine donusturuyoruz
            var rapor = await sorgu
                .GroupBy(r => new
                {
                    r.HizmetId,
                    HizmetAdi = r.Hizmet != null ? r.Hizmet.Ad : "Bilinmeyen Hizmet",
                    KlinikAdi = r.Hizmet != null && r.Hizmet.Klinik != null ? r.Hizmet.Klinik.Ad : "-"
                })
                .Select(g => new HizmetCiroRaporDto
                {
                    HizmetId = g.Key.HizmetId,
                    HizmetAdi = g.Key.HizmetAdi,
                    KlinikAdi = g.Key.KlinikAdi,
                    ToplamRandevuSayisi = g.Count(),
                    OnayliVeyaTamamlananSayisi = g.Count(r =>
                        r.Durum == RandevuDurumu.Onaylandi || r.Durum == RandevuDurumu.Tamamlandi),
                    // Sadece onaylanan ve tamamlanan randevularin ucreti ciroya eklenir
                    ToplamCiro = g
                        .Where(r => r.Durum == RandevuDurumu.Onaylandi || r.Durum == RandevuDurumu.Tamamlandi)
                        .Sum(r => (decimal?)r.Ucret) ?? 0m
                })
                .OrderByDescending(x => x.ToplamCiro)
                .ToListAsync();

            return rapor;
        }
    }
}