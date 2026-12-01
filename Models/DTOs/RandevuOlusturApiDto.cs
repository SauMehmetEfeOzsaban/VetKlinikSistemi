using System.ComponentModel.DataAnnotations;

namespace VetKlinikSistemi.Models.DTOs
{
    // POST /api/randevular ucuna gonderilecek istek modeli
    public class RandevuOlusturApiDto
    {
        [Required(ErrorMessage = "Evcil hayvan seçimi zorunludur.")]
        [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir evcil hayvan seçiniz.")]
        public int EvcilHayvanId { get; set; }

        [Required(ErrorMessage = "Hizmet seçimi zorunludur.")]
        [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir hizmet seçiniz.")]
        public int HizmetId { get; set; }

        [Required(ErrorMessage = "Veteriner seçimi zorunludur.")]
        [Range(1, int.MaxValue, ErrorMessage = "Geçerli bir veteriner seçiniz.")]
        public int VeterinerId { get; set; }

        [Required(ErrorMessage = "Randevu başlangıç tarih ve saati zorunludur.")]
        public DateTime BaslangicTarihSaati { get; set; }
    }

    // Randevu basariyla olusturuldugunda 201 Created ile donecek sade cevap modeli
    public class RandevuSonucDto
    {
        public int Id { get; set; }
        public int EvcilHayvanId { get; set; }
        public int HizmetId { get; set; }
        public int VeterinerId { get; set; }
        public DateTime BaslangicTarihSaati { get; set; }
        public DateTime BitisTarihSaati { get; set; }
        public int SureDakika { get; set; }
        public decimal Ucret { get; set; }
        public string Durum { get; set; } = string.Empty;
        public string Mesaj { get; set; } = string.Empty;
    }
}