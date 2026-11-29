namespace VetKlinikSistemi.Models.ViewModels
{
    // Secilen hizmet ve tarihte bos olan bir veterinerin uygun saat araligini tasir
    public class UygunSaatSlotuViewModel
    {
        public int VeterinerId { get; set; }
        public string VeterinerAdSoyad { get; set; } = string.Empty;
        public string? Unvan { get; set; }
        public TimeSpan BaslangicSaati { get; set; }
        public TimeSpan BitisSaati { get; set; }

        // Ekranda "09:30 - 10:00" seklinde gostermek icin yardimci ozellik
        public string SaatAraligiMetni => $"{BaslangicSaati:hh\\:mm} - {BitisSaati:hh\\:mm}";
    }
}