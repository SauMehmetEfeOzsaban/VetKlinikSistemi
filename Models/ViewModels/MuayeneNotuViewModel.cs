using System.ComponentModel.DataAnnotations;
using VetKlinikSistemi.Models.Entities;

namespace VetKlinikSistemi.Models.ViewModels
{
    // Veteriner hekimin muayene notu girerken veya guncellerken kullandigi form modeli
    public class MuayeneNotuViewModel
    {
        public int RandevuId { get; set; }

        // Ekranda bilgi amacli gosterilecek alanlar (formdan degistirilmez)
        public string? EvcilHayvanAd { get; set; }
        public string? HizmetAd { get; set; }
        public DateTime BaslangicTarihSaati { get; set; }
        public RandevuDurumu MevcutDurum { get; set; }

        [Required(ErrorMessage = "Muayene notu boş bırakılamaz.")]
        [StringLength(2000, MinimumLength = 5, ErrorMessage = "Muayene notu en az 5, en fazla 2000 karakter olmalıdır.")]
        [Display(Name = "Muayene Notu")]
        public string MuayeneNotu { get; set; } = string.Empty;
    }
}