using VetKlinikSistemi.Models.Entities;
using VetKlinikSistemi.Models.ViewModels;

namespace VetKlinikSistemi.Services.Interfaces
{
    // Randevu ile ilgili tum is kurallarinin tek yerden yonetildigi arayuz
    // MVC, REST API ve MCP araclari ayni servisi kullanacak
    public interface IRandevuServisi
    {
        // Secilen hizmet ve tarihe gore bos olan veteriner ve saatleri getirir
        Task<List<UygunSaatSlotuViewModel>> UygunSaatleriGetirAsync(int hizmetId, DateOnly tarih, int? haricRandevuId = null);

        // Yeni randevu olusturur, cakisma veya kural hatasi varsa sebebini doner
        Task<(bool Basarili, string Mesaj, Randevu? Randevu)> RandevuOlusturAsync(
            string kullaniciId,
            bool adminMi,
            int evcilHayvanId,
            int hizmetId,
            int veterinerId,
            DateTime baslangicTarihSaati);

        // Sadece "Bekliyor" durumundaki randevuyu gunceller (IDOR korumali)
        Task<(bool Basarili, string Mesaj)> RandevuGuncelleAsync(
            string kullaniciId,
            bool adminMi,
            int randevuId,
            int evcilHayvanId,
            int hizmetId,
            int veterinerId,
            DateTime baslangicTarihSaati);

        // Admin ise tum randevulari, uye ise sadece kendi hayvanlarinin randevularini getirir
        Task<List<Randevu>> KullaniciRandevulariniGetirAsync(string kullaniciId, bool adminMi, RandevuDurumu? durumFiltresi = null);

        // Tek bir randevunun detayini yetki kontrolu (IDOR) yaparak getirir
        Task<Randevu?> DetayGetirAsync(int randevuId, string kullaniciId, bool adminMi);

        // Randevuyu iptal eder (IDOR korumali)
        Task<(bool Basarili, string Mesaj)> RandevuIptalEtAsync(int randevuId, string kullaniciId, bool adminMi);

        // Randevuyu veritabanindan siler (IDOR korumali)
        Task<(bool Basarili, string Mesaj)> RandevuSilAsync(int randevuId, string kullaniciId, bool adminMi);

        

        // Giris yapan veterinerin sadece kendi randevularini (istege bagli durum filtresiyle) getirir
        Task<List<Randevu>> VeterinerRandevulariniGetirAsync(string veterinerKullaniciId, RandevuDurumu? durumFiltresi = null);

        // Veterinerin kendi randevusunun detayini ve hastanin asi/muayene gecmisini getirir (IDOR korumali)
        Task<Randevu?> VeterinerRandevuDetayGetirAsync(int randevuId, string veterinerKullaniciId);

        // Bekliyor durumundaki randevuyu Admin veya ilgili Veteriner onaylar
        Task<(bool Basarili, string Mesaj)> RandevuOnaylaAsync(int randevuId, string kullaniciId, bool adminMi);

        // Bekliyor durumundaki randevuyu Admin veya ilgili Veteriner reddeder
        Task<(bool Basarili, string Mesaj)> RandevuReddetAsync(int randevuId, string kullaniciId, bool adminMi);

        // Onaylanmis randevuyu Tamamlandi yapar ve muayene notunu kaydeder/gunceller (sadece ilgili veteriner)
        Task<(bool Basarili, string Mesaj)> MuayeneNotuKaydetAsync(int randevuId, string veterinerKullaniciId, string muayeneNotu);
    }
}