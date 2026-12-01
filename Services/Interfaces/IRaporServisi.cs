using VetKlinikSistemi.Models.DTOs;

namespace VetKlinikSistemi.Services.Interfaces
{
    // Raporlama ve istatistik sorgularini tek yerde toplayan servis arayuzu
    public interface IRaporServisi
    {
        // Hizmet turune gore randevu sayisi ve ciro raporunu LINQ GroupBy ile hesaplar
        Task<List<HizmetCiroRaporDto>> HizmetCiroRaporuGetirAsync(DateTime? baslangicTarihi = null, DateTime? bitisTarihi = null);
    }
}