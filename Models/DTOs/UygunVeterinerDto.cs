namespace VetKlinikSistemi.Models.DTOs
{
    // Belirli bir tarih ve hizmet icin uygun hekimleri ve bos saatlerini donduren DTO
    public class UygunVeterinerDto
    {
        public int VeterinerId { get; set; }
        public string VeterinerAdSoyad { get; set; } = string.Empty;
        public string? Unvan { get; set; }

        // O gun icin hekimin musait oldugu saat araliklari (orn: "09:00 - 09:30")
        public List<string> UygunSaatler { get; set; } = new();
    }
}