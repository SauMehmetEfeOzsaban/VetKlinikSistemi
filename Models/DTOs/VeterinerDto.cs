namespace VetKlinikSistemi.Models.DTOs
{
    // Veteriner listeleme API'sinden disariya donecek veri modeli (Entity yerine DTO kullanilir)
    public class VeterinerDto
    {
        public int Id { get; set; }
        public string AdSoyad { get; set; } = string.Empty;
        public string? Unvan { get; set; }
        public int KlinikId { get; set; }
        public string KlinikAdi { get; set; } = string.Empty;

        // Hekimin sahip oldugu uzmanlik alanlarinin adlari
        public List<string> UzmanlikAlanlari { get; set; } = new();

        // Hekimin verebildigi hizmetlerin adlari
        public List<string> Hizmetler { get; set; } = new();
    }
}