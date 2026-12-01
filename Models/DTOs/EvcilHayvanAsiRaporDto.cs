namespace VetKlinikSistemi.Models.DTOs
{
    // Tek bir asi kaydini temsil eden DTO
    public class AsiKaydiDto
    {
        public int Id { get; set; }
        public string AsiAdi { get; set; } = string.Empty;
        public DateTime YapildigiTarih { get; set; }
        public DateTime? SonrakiDozTarihi { get; set; }
    }

    // Bir evcil hayvanin gecmis ve yaklasan asilarini birlikte donen rapor DTO'su
    public class EvcilHayvanAsiRaporDto
    {
        public int EvcilHayvanId { get; set; }
        public string EvcilHayvanAdi { get; set; } = string.Empty;
        public string Tur { get; set; } = string.Empty;
        public string Irk { get; set; } = string.Empty;

        // Tum gecmis asi kayitlari
        public List<AsiKaydiDto> GecmisAsilar { get; set; } = new();

        // Sonraki doz tarihi bugun veya ileri bir tarih olan yaklasan asilar
        public List<AsiKaydiDto> YaklasanAsilar { get; set; } = new();
    }
}