namespace VetKlinikSistemi.Models.DTOs
{
    // Hizmet turune gore randevu sayisi ve toplam ciro raporunu tasiyan DTO
    public class HizmetCiroRaporDto
    {
        public int HizmetId { get; set; }
        public string HizmetAdi { get; set; } = string.Empty;
        public string KlinikAdi { get; set; } = string.Empty;
        public int ToplamRandevuSayisi { get; set; }
        public int OnayliVeyaTamamlananSayisi { get; set; }

        // Iptal ve reddedilenler haric, onaylanan veya tamamlanan randevularin toplam ucreti
        public decimal ToplamCiro { get; set; }
    }
}