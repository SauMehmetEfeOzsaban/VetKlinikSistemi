using System.ComponentModel;
using System.Globalization;
using System.Security.Claims;
using System.Text;
using ModelContextProtocol.Server;
using VetKlinikSistemi.Services.Interfaces;

namespace VetKlinikSistemi.Mcp
{
    // Yapay zeka asistanlarinin (MCP Inspector, Claude Desktop, VS Code vb.) cagirabilecegi
    // MCP araclarini iceren sinif. Tum is kurallari icin MVC ve REST API ile ayni servisleri kullanir.
    [McpServerToolType]
    public class VetKlinikMcpAraclari
    {
        private readonly IRandevuServisi _randevuServisi;
        private readonly IAsiKaydiServisi _asiKaydiServisi;
        private readonly IEvcilHayvanServisi _evcilHayvanServisi;
        private readonly IHttpContextAccessor _httpContextAccessor;

        public VetKlinikMcpAraclari(
            IRandevuServisi randevuServisi,
            IAsiKaydiServisi asiKaydiServisi,
            IEvcilHayvanServisi evcilHayvanServisi,
            IHttpContextAccessor httpContextAccessor)
        {
            _randevuServisi = randevuServisi;
            _asiKaydiServisi = asiKaydiServisi;
            _evcilHayvanServisi = evcilHayvanServisi;
            _httpContextAccessor = httpContextAccessor;
        }

        // Token dogrulamasindan gecen aktif kullanicinin ID bilgisini HttpContext uzerinden alir
        private string? AktifKullaniciIdGetir()
        {
            return _httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.NameIdentifier);
        }

        // 1. ARAC: Secilen hizmet ve tarihte bos olan veteriner hekimleri ve saatleri listeler
        [McpServerTool(Name = "uygun_saatler")]
        [Description("Belirtilen hizmet ID ve tarih (yyyy-MM-dd) icin musait olan veteriner hekimleri ve bos randevu saatlerini listeler.")]
        public async Task<string> UygunSaatlerAsync(
            [Description("Hizmetin veritabanindaki ID numarasi (ornek: 1)")] int hizmetId,
            [Description("Randevu tarihi (yyyy-MM-dd formatinda, ornek: 2026-12-10)")] string tarih)
        {
            // Tarih formati kontrolu
            if (!DateOnly.TryParseExact(tarih, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var secilenTarih))
            {
                return "Hata: Tarih formatı geçersiz. Lütfen yyyy-MM-dd formatında girin (örnek: 2026-12-10).";
            }

            // MVC ve REST API ile birebir ayni randevu servisini cagiriyoruz
            var uygunSlotlar = await _randevuServisi.UygunSaatleriGetirAsync(hizmetId, secilenTarih);

            if (uygunSlotlar == null || uygunSlotlar.Count == 0)
            {
                return $"{secilenTarih:dd.MM.yyyy} tarihinde {hizmetId} numaralı hizmet için uygun veteriner veya boş saat bulunamadı.";
            }

            // Sonuclari yapay zekanin ve kullanicinin rahat okuyabilecegi sekilde metne donusturuyoruz
            var sonuc = new StringBuilder();
            sonuc.AppendLine($"{secilenTarih:dd.MM.yyyy} tarihi için uygun randevu saatleri (Hizmet ID: {hizmetId}):");

            // Veteriner bazinda gruplayarak listeliyoruz
            var gruplar = uygunSlotlar.GroupBy(s => new { s.VeterinerId, s.VeterinerAdSoyad, s.Unvan });

            foreach (var grup in gruplar)
            {
                var unvanMetni = string.IsNullOrWhiteSpace(grup.Key.Unvan) ? "" : $"{grup.Key.Unvan} ";
                sonuc.AppendLine($"\n- {unvanMetni}{grup.Key.VeterinerAdSoyad} (Veteriner ID: {grup.Key.VeterinerId}):");

                foreach (var slot in grup)
                {
                    sonuc.AppendLine($"  * {slot.SaatAraligiMetni}");
                }
            }

            return sonuc.ToString();
        }

        // 2. ARAC: Sadece token sahibi kullanicinin kendi evcil hayvaninin gecmis ve yaklasan asilarini doner
        [McpServerTool(Name = "asi_takvimi")]
        [Description("Giris yapan kullanicinin kendi evcil hayvaninin gecmis ve yaklasan asi kayitlarini getirir.")]
        public async Task<string> AsiTakvimiAsync(
            [Description("Evcil hayvanin adi (ornek: Pamuk)")] string hayvanAdi)
        {
            var kullaniciId = AktifKullaniciIdGetir();
            if (string.IsNullOrEmpty(kullaniciId))
            {
                return "Hata: Kullanıcı kimliği doğrulanamadı.";
            }

            if (string.IsNullOrWhiteSpace(hayvanAdi))
            {
                return "Hata: Lütfen bir evcil hayvan adı belirtin.";
            }

            // Servis katmani sadece bu kullaniciId'ye ait hayvani arar (baskasinin verisi asla donmez)
            var (hayvan, asilar) = await _asiKaydiServisi.HayvanAdinaGoreAsiTakvimiGetirAsync(kullaniciId, hayvanAdi.Trim());

            if (hayvan == null)
            {
                return $"Hesabınızda '{hayvanAdi}' adında bir evcil hayvan bulunamadı.";
            }

            if (asilar == null || asilar.Count == 0)
            {
                return $"{hayvan.Ad} ({hayvan.Tur}) için sistemde kayıtlı aşı bilgisi bulunmamaktadır.";
            }

            var bugun = DateTime.Today;
            var sonuc = new StringBuilder();
            sonuc.AppendLine($"{hayvan.Ad} ({hayvan.Tur} - {hayvan.Irk}) Aşı Takvimi:");

            // Yaklasan asilar (sonraki doz tarihi bugun veya ileride olanlar)
            var yaklasanlar = asilar
                .Where(a => a.SonrakiDozTarihi.HasValue && a.SonrakiDozTarihi.Value.Date >= bugun)
                .OrderBy(a => a.SonrakiDozTarihi)
                .ToList();

            sonuc.AppendLine("\nYaklaşan Aşılar:");
            if (yaklasanlar.Count == 0)
            {
                sonuc.AppendLine("- Planlanmış yaklaşan aşı bulunmuyor.");
            }
            else
            {
                foreach (var asi in yaklasanlar)
                {
                    sonuc.AppendLine($"- {asi.AsiAdi}: Sonraki doz tarihi {asi.SonrakiDozTarihi:dd.MM.yyyy} (Son yapılma: {asi.YapildigiTarih:dd.MM.yyyy})");
                }
            }

            // Gecmis asilar (yapilmis tum asilar yeniden eskiye)
            sonuc.AppendLine("\nGeçmiş Aşı Kayıtları:");
            foreach (var asi in asilar.OrderByDescending(a => a.YapildigiTarih))
            {
                var sonrakiBilgi = asi.SonrakiDozTarihi.HasValue
                    ? $" | Sonraki Doz: {asi.SonrakiDozTarihi:dd.MM.yyyy}"
                    : "";
                sonuc.AppendLine($"- {asi.AsiAdi}: Yapıldığı Tarih {asi.YapildigiTarih:dd.MM.yyyy}{sonrakiBilgi}");
            }

            return sonuc.ToString();
        }

        // 3. ARAC (VERI YAZAN ARAC): "Bekliyor" durumunda yeni randevu olusturur, cakisma varsa nedenini aciklar
        [McpServerTool(Name = "randevu_olustur")]
        [Description("Kullanicinin kendi evcil hayvani icin 'Bekliyor' durumunda yeni randevu olusturur. Cakisma veya kural hatasi varsa nedenini doner.")]
        public async Task<string> RandevuOlusturAsync(
            [Description("Evcil hayvanin adi (ornek: Pamuk)")] string hayvanAdi,
            [Description("Alinacak hizmetin ID numarasi (ornek: 1)")] int hizmetId,
            [Description("Randevu alinacak veteriner hekimin ID numarasi (ornek: 1)")] int veterinerId,
            [Description("Randevu tarih ve saati (yyyy-MM-dd HH:mm formatinda, ornek: 2026-12-10 10:00)")] string tarihSaat)
        {
            var kullaniciId = AktifKullaniciIdGetir();
            if (string.IsNullOrEmpty(kullaniciId))
            {
                return "Hata: Kullanıcı kimliği doğrulanamadı.";
            }

            // Hem "yyyy-MM-dd HH:mm" hem de ISO "yyyy-MM-ddTHH:mm" formatlarini kabul ediyoruz
            string[] kabulEdilenFormatlar = { "yyyy-MM-dd HH:mm", "yyyy-MM-ddTHH:mm", "yyyy-MM-dd HH:mm:ss" };
            if (!DateTime.TryParseExact(tarihSaat.Trim(), kabulEdilenFormatlar, CultureInfo.InvariantCulture, DateTimeStyles.None, out var baslangicTarihSaati))
            {
                return "Hata: Tarih ve saat formatı geçersiz. Lütfen 'yyyy-MM-dd HH:mm' formatında girin (örnek: 2026-12-10 10:00).";
            }

            // Guvenlik geregi adminMi = false gondererek sadece token sahibi kullanicinin kendi hayvanlarini ariyoruz
            var kullanicininHayvanlari = await _evcilHayvanServisi.ListeleAsync(kullaniciId, adminMi: false);
            var secilenHayvan = kullanicininHayvanlari.FirstOrDefault(h =>
                h.Ad.Equals(hayvanAdi.Trim(), StringComparison.OrdinalIgnoreCase));

            if (secilenHayvan == null)
            {
                return $"Hata: Hesabınızda '{hayvanAdi}' adında bir evcil hayvan bulunamadı. Sadece kendi kayıtlı hayvanlarınız için randevu oluşturabilirsiniz.";
            }

            // Randevu motoru (cakisma, hizmet suresi, hekim musaitligi) ortak servis uzerinden calisir
            var (basarili, mesaj, randevu) = await _randevuServisi.RandevuOlusturAsync(
                kullaniciId: kullaniciId,
                adminMi: false,
                evcilHayvanId: secilenHayvan.Id,
                hizmetId: hizmetId,
                veterinerId: veterinerId,
                baslangicTarihSaati: baslangicTarihSaati);

            if (!basarili)
            {
                // Cakisma veya musait olmama sebebini servisin dondugu net aciklamayla iletiyoruz
                return $"Randevu oluşturulamadı. Nedeni: {mesaj}";
            }

            return $"Randevu başarıyla oluşturuldu!\n" +
                   $"- Randevu No: #{randevu!.Id}\n" +
                   $"- Evcil Hayvan: {secilenHayvan.Ad}\n" +
                   $"- Tarih ve Saat: {randevu.BaslangicTarihSaati:dd.MM.yyyy HH:mm} - {randevu.BitisTarihSaati:HH:mm}\n" +
                   $"- Süre: {randevu.SureDakika} dakika\n" +
                   $"- Ücret: {randevu.Ucret:C2}\n" +
                   $"- Durum: Bekliyor (Admin veya ilgili veteriner onayı bekleniyor)";
        }
    }
}