using Microsoft.EntityFrameworkCore;
using VetKlinikSistemi.Data;
using VetKlinikSistemi.Models.Entities;
using VetKlinikSistemi.Models.ViewModels;
using VetKlinikSistemi.Services.Interfaces;

namespace VetKlinikSistemi.Services.Implementations
{
    // Randevu ile ilgili tum is kurallari tek merkezde (bu serviste) toplanir.
    // MVC sayfalari, REST API ve MCP araclari ayni kurallari kullansin diye bu yapiyi kurduk.
    public class RandevuServisi : IRandevuServisi
    {
        private readonly UygulamaDbContext _context;

        // Veritabanina erismek icin UygulamaDbContext'i Dependency Injection ile aliyoruz
        public RandevuServisi(UygulamaDbContext context)
        {
            _context = context;
        }

        // Secilen hizmet ve tarih icin bos olan tum veterinerleri ve saat dilimlerini hesaplar.
        // haricRandevuId: Randevu duzenlerken randevunun kendi eski saatiyle cakismamasi icin kullanilir.
        public async Task<List<UygunSaatSlotuViewModel>> UygunSaatleriGetirAsync(
            int hizmetId,
            DateOnly tarih,
            int? haricRandevuId = null)
        {
            var sonuc = new List<UygunSaatSlotuViewModel>();

            // Bugunden onceki bir tarih secildiyse hic bos saat donmeye gerek yok
            if (tarih < DateOnly.FromDateTime(DateTime.Today))
                return sonuc;

            // Secilen hizmeti ve bagli oldugu klinigi (acilis/kapanis saati icin) veritabanindan cekiyoruz
            var hizmet = await _context.Hizmetler
                .Include(h => h.Klinik)
                .FirstOrDefaultAsync(h => h.Id == hizmetId);

            if (hizmet == null || hizmet.Klinik == null)
                return sonuc;

            // Secilen tarihin haftanin hangi gunu oldugunu ve gunun baslangic/bitis sinirini buluyoruz
            var gun = tarih.DayOfWeek;
            var gunBaslangici = tarih.ToDateTime(TimeOnly.MinValue);
            var gunBitisi = gunBaslangici.AddDays(1);

            // Ayni klinikte calisan ve bu hizmeti verebilen veterinerleri, musaitlik saatleriyle birlikte getiriyoruz
            var veterinerler = await _context.Veterinerler
                .Include(v => v.Musaitlikler)
                .Where(v => v.KlinikId == hizmet.KlinikId &&
                            v.VeterinerHizmetler.Any(vh => vh.HizmetId == hizmetId))
                .OrderBy(v => v.AdSoyad)
                .ToListAsync();

            if (!veterinerler.Any())
                return sonuc;

            var veterinerIdleri = veterinerler.Select(v => v.Id).ToList();

            // O gun icindeki aktif randevulari cekiyoruz.
            // IptalEdildi ve Reddedildi olan randevular saati bos biraktigi icin dahil edilmez.
            var aktifRandevular = await _context.Randevular
                .Where(r => veterinerIdleri.Contains(r.VeterinerId) &&
                            r.BaslangicTarihSaati >= gunBaslangici &&
                            r.BaslangicTarihSaati < gunBitisi &&
                            r.Durum != RandevuDurumu.IptalEdildi &&
                            r.Durum != RandevuDurumu.Reddedildi &&
                            (!haricRandevuId.HasValue || r.Id != haricRandevuId.Value))
                .ToListAsync();

            // Saat dilimlerini kacar dakika arayla tarayacagimiz (kisa hizmetlerde 15 dk, digerlerinde 30 dk)
            int adimDakika = hizmet.SureDakika < 30 ? 15 : 30;
            var simdi = DateTime.Now;

            // Her uygun veteriner icin tek tek bos saatleri hesapliyoruz
            foreach (var vet in veterinerler)
            {
                // Veterinerin sadece secilen gundeki calisma saatlerini al
                var gunlukMusaitlikler = vet.Musaitlikler
                    .Where(m => m.Gun == gun)
                    .OrderBy(m => m.BaslangicSaati)
                    .ToList();

                // Sadece bu veterinere ait o gunku mevcut randevulari ayir
                var vetRandevulari = aktifRandevular
                    .Where(r => r.VeterinerId == vet.Id)
                    .ToList();

                foreach (var musaitlik in gunlukMusaitlikler)
                {
                    // Hem klinigin acik oldugu hem veterinerin musait oldugu ortak baslangic ve bitis saatini bul
                    var baslangic = musaitlik.BaslangicSaati > hizmet.Klinik.AcilisSaati
                        ? musaitlik.BaslangicSaati
                        : hizmet.Klinik.AcilisSaati;

                    var bitis = musaitlik.BitisSaati < hizmet.Klinik.KapanisSaati
                        ? musaitlik.BitisSaati
                        : hizmet.Klinik.KapanisSaati;

                    var mevcutSaat = baslangic;

                    // Hizmetin suresi eklendiginde calisma bitis saatini asmadigi surece slotlari kontrol et
                    while (mevcutSaat.Add(TimeSpan.FromMinutes(hizmet.SureDakika)) <= bitis)
                    {
                        var slotBaslangic = tarih.ToDateTime(TimeOnly.FromTimeSpan(mevcutSaat));
                        var slotBitis = slotBaslangic.AddMinutes(hizmet.SureDakika);

                        // Bugun secildiyse su andan onceki saatleri listeye ekleme
                        if (slotBaslangic > simdi)
                        {
                            // Iki zaman araliginin cakisma formulu:
                            // YeniBaslangic < MevcutBitis VE YeniBitis > MevcutBaslangic
                            bool cakisiyorMu = vetRandevulari.Any(r =>
                                slotBaslangic < r.BitisTarihSaati &&
                                slotBitis > r.BaslangicTarihSaati);

                            // Cakisma yoksa bu saat dilimini uygun listeye ekle
                            if (!cakisiyorMu)
                            {
                                sonuc.Add(new UygunSaatSlotuViewModel
                                {
                                    VeterinerId = vet.Id,
                                    VeterinerAdSoyad = vet.AdSoyad,
                                    Unvan = vet.Unvan,
                                    BaslangicSaati = mevcutSaat,
                                    BitisSaati = mevcutSaat.Add(TimeSpan.FromMinutes(hizmet.SureDakika))
                                });
                            }
                        }

                        // Bir sonraki saat adimina gec
                        mevcutSaat = mevcutSaat.Add(TimeSpan.FromMinutes(adimDakika));
                    }
                }
            }

            // Sonuclari saate ve veteriner adina gore sirali dondur
            return sonuc
                .OrderBy(s => s.BaslangicSaati)
                .ThenBy(s => s.VeterinerAdSoyad)
                .ToList();
        }

        // Yeni randevu olusturur; tum kurallari ve cakismalari sunucu tarafinda tekrar kontrol eder
        public async Task<(bool Basarili, string Mesaj, Randevu? Randevu)> RandevuOlusturAsync(
            string kullaniciId,
            bool adminMi,
            int evcilHayvanId,
            int hizmetId,
            int veterinerId,
            DateTime baslangicTarihSaati)
        {
            // Ortak is kurallarini ve cakisma kontrolunu calistiriyoruz
            var kontrol = await RandevuKurallariniKontrolEtAsync(
                kullaniciId, adminMi, evcilHayvanId, hizmetId, veterinerId, baslangicTarihSaati, null);

            if (!kontrol.Basarili || kontrol.Hizmet == null)
                return (false, kontrol.Mesaj, null);

            // Yeni randevu nesnesini olusturuyoruz (ilk durum her zaman Bekliyor olur)
            var yeniRandevu = new Randevu
            {
                EvcilHayvanId = evcilHayvanId,
                VeterinerId = veterinerId,
                HizmetId = hizmetId,
                KlinikId = kontrol.Hizmet.KlinikId,
                BaslangicTarihSaati = baslangicTarihSaati,
                BitisTarihSaati = baslangicTarihSaati.AddMinutes(kontrol.Hizmet.SureDakika),
                // Hizmet fiyati/suresi ileride degisse bile randevu anindaki degeri koruyoruz
                SureDakika = kontrol.Hizmet.SureDakika,
                Ucret = kontrol.Hizmet.Ucret,
                Durum = RandevuDurumu.Bekliyor,
                OlusturulmaTarihi = DateTime.Now
            };

            _context.Randevular.Add(yeniRandevu);
            await _context.SaveChangesAsync();

            return (true, "Randevunuz başarıyla oluşturuldu. Onay bekleniyor.", yeniRandevu);
        }

        // Sadece "Bekliyor" durumundaki bir randevuyu gunceller (IDOR korumali)
        public async Task<(bool Basarili, string Mesaj)> RandevuGuncelleAsync(
            string kullaniciId,
            bool adminMi,
            int randevuId,
            int evcilHayvanId,
            int hizmetId,
            int veterinerId,
            DateTime baslangicTarihSaati)
        {
            var randevu = await _context.Randevular
                .Include(r => r.EvcilHayvan)
                .FirstOrDefaultAsync(r => r.Id == randevuId);

            if (randevu == null)
                return (false, "Güncellenecek randevu bulunamadı.");

            // IDOR korumasi: Admin degilse sadece kendi hayvaninin randevusunu degistirebilir
            if (!adminMi && randevu.EvcilHayvan?.SahipId != kullaniciId)
                return (false, "Bu randevuyu güncelleme yetkiniz yok.");

            // Onaylanmis, tamamlanmis veya iptal edilmis randevu uye tarafindan degistirilemez
            if (randevu.Durum != RandevuDurumu.Bekliyor)
                return (false, "Sadece 'Bekliyor' durumundaki randevular güncellenebilir.");

            // Kendi eski saatiyle cakismamasi icin haricRandevuId olarak randevuId gonderiyoruz
            var kontrol = await RandevuKurallariniKontrolEtAsync(
                kullaniciId, adminMi, evcilHayvanId, hizmetId, veterinerId, baslangicTarihSaati, randevuId);

            if (!kontrol.Basarili || kontrol.Hizmet == null)
                return (false, kontrol.Mesaj);

            // Yeni bilgileri randevu kaydina yazip veritabanini guncelliyoruz
            randevu.EvcilHayvanId = evcilHayvanId;
            randevu.VeterinerId = veterinerId;
            randevu.HizmetId = hizmetId;
            randevu.KlinikId = kontrol.Hizmet.KlinikId;
            randevu.BaslangicTarihSaati = baslangicTarihSaati;
            randevu.BitisTarihSaati = baslangicTarihSaati.AddMinutes(kontrol.Hizmet.SureDakika);
            randevu.SureDakika = kontrol.Hizmet.SureDakika;
            randevu.Ucret = kontrol.Hizmet.Ucret;

            await _context.SaveChangesAsync();
            return (true, "Randevunuz başarıyla güncellendi.");
        }

        // Admin ise tum randevulari, Uye ise sadece kendi hayvanlarinin randevularini listeler.
        // Istege bagli olarak durumFiltresi ile (Bekliyor, Onaylandi vb.) suzme yapilabilir.
        public async Task<List<Randevu>> KullaniciRandevulariniGetirAsync(
            string kullaniciId,
            bool adminMi,
            RandevuDurumu? durumFiltresi = null)
        {
            var sorgu = _context.Randevular
                .Include(r => r.EvcilHayvan)
                    .ThenInclude(e => e!.Sahip)
                .Include(r => r.Veteriner)
                .Include(r => r.Hizmet)
                .Include(r => r.Klinik)
                .AsQueryable();

            // Admin degilse sadece kendi hayvanlarina ait kayitlari gorebilir
            if (!adminMi)
            {
                sorgu = sorgu.Where(r => r.EvcilHayvan != null && r.EvcilHayvan.SahipId == kullaniciId);
            }

            // Durum filtresi secildiyse sorguya ekle
            if (durumFiltresi.HasValue)
            {
                sorgu = sorgu.Where(r => r.Durum == durumFiltresi.Value);
            }

            return await sorgu
                .OrderByDescending(r => r.BaslangicTarihSaati)
                .ToListAsync();
        }

        // Tek bir randevunun detayini getirir (IDOR korumali)
        public async Task<Randevu?> DetayGetirAsync(int randevuId, string kullaniciId, bool adminMi)
        {
            var randevu = await _context.Randevular
                .Include(r => r.EvcilHayvan)
                    .ThenInclude(e => e!.Sahip)
                .Include(r => r.Veteriner)
                .Include(r => r.Hizmet)
                .Include(r => r.Klinik)
                .FirstOrDefaultAsync(r => r.Id == randevuId);

            if (randevu == null)
                return null;

            // IDOR korumasi: Uye adres cubugundan id degistirerek baskasinin randevusunu goremez
            if (!adminMi && randevu.EvcilHayvan?.SahipId != kullaniciId)
                return null;

            return randevu;
        }

        // Randevuyu iptal durumuna ceker (veritabanindan silmeden gecmiste saklar)
        public async Task<(bool Basarili, string Mesaj)> RandevuIptalEtAsync(int randevuId, string kullaniciId, bool adminMi)
        {
            var randevu = await _context.Randevular
                .Include(r => r.EvcilHayvan)
                .FirstOrDefaultAsync(r => r.Id == randevuId);

            if (randevu == null)
                return (false, "Randevu bulunamadı.");

            // IDOR korumasi
            if (!adminMi && randevu.EvcilHayvan?.SahipId != kullaniciId)
                return (false, "Bu randevuyu iptal etme yetkiniz yok.");

            if (randevu.Durum == RandevuDurumu.Tamamlandi)
                return (false, "Tamamlanmış bir randevu iptal edilemez.");

            if (randevu.Durum == RandevuDurumu.IptalEdildi)
                return (false, "Bu randevu zaten iptal edilmiş.");

            randevu.Durum = RandevuDurumu.IptalEdildi;
            await _context.SaveChangesAsync();

            return (true, "Randevu iptal edildi.");
        }

        // Randevu kaydini veritabanindan tamamen siler
        public async Task<(bool Basarili, string Mesaj)> RandevuSilAsync(int randevuId, string kullaniciId, bool adminMi)
        {
            var randevu = await _context.Randevular
                .Include(r => r.EvcilHayvan)
                .FirstOrDefaultAsync(r => r.Id == randevuId);

            if (randevu == null)
                return (false, "Silinecek randevu bulunamadı.");

            // IDOR korumasi
            if (!adminMi && randevu.EvcilHayvan?.SahipId != kullaniciId)
                return (false, "Bu randevuyu silme yetkiniz yok.");

            // Normal uye onaylanmis veya tamamlanmis randevuyu silemesin
            if (!adminMi && (randevu.Durum == RandevuDurumu.Onaylandi || randevu.Durum == RandevuDurumu.Tamamlandi))
                return (false, "Onaylanmış veya tamamlanmış randevular silinemez.");

            _context.Randevular.Remove(randevu);
            await _context.SaveChangesAsync();

            return (true, "Randevu kaydı silindi.");
        }

        // Giris yapan veteriner hekimin sadece kendi randevularini listeler
        public async Task<List<Randevu>> VeterinerRandevulariniGetirAsync(
            string veterinerKullaniciId,
            RandevuDurumu? durumFiltresi = null)
        {
            var sorgu = _context.Randevular
                .Include(r => r.EvcilHayvan)
                    .ThenInclude(e => e!.Sahip)
                .Include(r => r.Veteriner)
                .Include(r => r.Hizmet)
                .Include(r => r.Klinik)
                // Sadece oturum acan veterinerin KullaniciId'si ile eslesen randevulari getir
                .Where(r => r.Veteriner != null && r.Veteriner.KullaniciId == veterinerKullaniciId);

            if (durumFiltresi.HasValue)
            {
                sorgu = sorgu.Where(r => r.Durum == durumFiltresi.Value);
            }

            return await sorgu
                .OrderByDescending(r => r.BaslangicTarihSaati)
                .ToListAsync();
        }

        // Veterinerin kendi randevusunun detayini ve hastanin tum asi/muayene gecmisini getirir
        public async Task<Randevu?> VeterinerRandevuDetayGetirAsync(int randevuId, string veterinerKullaniciId)
        {
            var randevu = await _context.Randevular
                .Include(r => r.Veteriner)
                .Include(r => r.Hizmet)
                .Include(r => r.Klinik)
                .Include(r => r.EvcilHayvan)
                    .ThenInclude(e => e!.Sahip)
                // Hastanin gecmis asilarini da ekranda gostermek icin dahil ediyoruz
                .Include(r => r.EvcilHayvan)
                    .ThenInclude(e => e!.AsiKayitlari)
                // Hastanin onceki randevu ve muayene notlarini gostermek icin dahil ediyoruz
                .Include(r => r.EvcilHayvan)
                    .ThenInclude(e => e!.Randevular)
                        .ThenInclude(gecmis => gecmis.Hizmet)
                .Include(r => r.EvcilHayvan)
                    .ThenInclude(e => e!.Randevular)
                        .ThenInclude(gecmis => gecmis.Veteriner)
                .FirstOrDefaultAsync(r => r.Id == randevuId);

            if (randevu == null)
                return null;

            // Veteriner seviyesi IDOR korumasi: Baska bir hekimin randevusunu goremez
            if (randevu.Veteriner?.KullaniciId != veterinerKullaniciId)
                return null;

            return randevu;
        }

        // Bekliyor durumundaki randevuyu Admin veya ilgili Veteriner onaylar
        public async Task<(bool Basarili, string Mesaj)> RandevuOnaylaAsync(int randevuId, string kullaniciId, bool adminMi)
        {
            var randevu = await _context.Randevular
                .Include(r => r.Veteriner)
                .FirstOrDefaultAsync(r => r.Id == randevuId);

            if (randevu == null)
                return (false, "Onaylanacak randevu bulunamadı.");

            // Yetki ve IDOR kontrolu: Admin degilse sadece kendi randevusunu onaylayabilir
            if (!adminMi && randevu.Veteriner?.KullaniciId != kullaniciId)
                return (false, "Bu randevuyu onaylama yetkiniz yok.");

            // Sadece Bekliyor durumundaki randevu onaylanabilir
            if (randevu.Durum != RandevuDurumu.Bekliyor)
                return (false, "Sadece 'Bekliyor' durumundaki randevular onaylanabilir.");

            randevu.Durum = RandevuDurumu.Onaylandi;
            await _context.SaveChangesAsync();

            return (true, "Randevu başarıyla onaylandı.");
        }

        // Bekliyor durumundaki randevuyu Admin veya ilgili Veteriner reddeder
        public async Task<(bool Basarili, string Mesaj)> RandevuReddetAsync(int randevuId, string kullaniciId, bool adminMi)
        {
            var randevu = await _context.Randevular
                .Include(r => r.Veteriner)
                .FirstOrDefaultAsync(r => r.Id == randevuId);

            if (randevu == null)
                return (false, "Reddedilecek randevu bulunamadı.");

            // Yetki ve IDOR kontrolu: Admin degilse sadece kendi randevusunu reddedebilir
            if (!adminMi && randevu.Veteriner?.KullaniciId != kullaniciId)
                return (false, "Bu randevuyu reddetme yetkiniz yok.");

            // Sadece Bekliyor durumundaki randevu reddedilebilir
            if (randevu.Durum != RandevuDurumu.Bekliyor)
                return (false, "Sadece 'Bekliyor' durumundaki randevular reddedilebilir.");

            randevu.Durum = RandevuDurumu.Reddedildi;
            await _context.SaveChangesAsync();

            return (true, "Randevu reddedildi.");
        }

        // Onaylanmis (veya daha once tamamlanmis) randevuya muayene notu kaydeder ve durumu Tamamlandi yapar
        public async Task<(bool Basarili, string Mesaj)> MuayeneNotuKaydetAsync(
            int randevuId,
            string veterinerKullaniciId,
            string muayeneNotu)
        {
            if (string.IsNullOrWhiteSpace(muayeneNotu))
                return (false, "Muayene notu boş bırakılamaz.");

            var randevu = await _context.Randevular
                .Include(r => r.Veteriner)
                .FirstOrDefaultAsync(r => r.Id == randevuId);

            if (randevu == null)
                return (false, "Randevu bulunamadı.");

            // Veteriner seviyesi IDOR korumasi: Baska hekimin randevusuna not giremez
            if (randevu.Veteriner?.KullaniciId != veterinerKullaniciId)
                return (false, "Bu randevuya muayene notu girme yetkiniz yok.");

            // Bekleyen, reddedilen veya iptal edilen randevuya muayene notu girilmesini engelliyoruz
            if (randevu.Durum != RandevuDurumu.Onaylandi && randevu.Durum != RandevuDurumu.Tamamlandi)
                return (false, "Muayene notu sadece onaylanmış veya tamamlanmış randevulara girilebilir.");

            randevu.MuayeneNotu = muayeneNotu.Trim();
            randevu.Durum = RandevuDurumu.Tamamlandi;
            await _context.SaveChangesAsync();

            return (true, "Muayene notu kaydedildi ve randevu tamamlandı olarak işaretlendi.");
        }

        // Olusturma ve guncellemede kod tekrari yapmamak icin tum kurallar burada tek yerde kontrol edilir
        private async Task<(bool Basarili, string Mesaj, Hizmet? Hizmet)> RandevuKurallariniKontrolEtAsync(
            string kullaniciId,
            bool adminMi,
            int evcilHayvanId,
            int hizmetId,
            int veterinerId,
            DateTime baslangicTarihSaati,
            int? haricRandevuId)
        {
            // 1. Gecmis tarih ve saate randevu alinmasini engelle
            if (baslangicTarihSaati <= DateTime.Now)
                return (false, "Geçmiş bir tarih veya saate randevu alınamaz.", null);

            // 2. Evcil hayvan veritabaninda var mi ve bu kullaniciya mi ait? (IDOR korumasi)
            var hayvan = await _context.EvcilHayvanlar.FirstOrDefaultAsync(e => e.Id == evcilHayvanId);
            if (hayvan == null)
                return (false, "Seçilen evcil hayvan bulunamadı.", null);

            if (!adminMi && hayvan.SahipId != kullaniciId)
                return (false, "Sadece kendi evcil hayvanlarınız için randevu alabilirsiniz.", null);

            // 3. Secilen hizmet ve bagli oldugu klinik gecerli mi?
            var hizmet = await _context.Hizmetler
                .Include(h => h.Klinik)
                .FirstOrDefaultAsync(h => h.Id == hizmetId);

            if (hizmet == null || hizmet.Klinik == null)
                return (false, "Seçilen hizmet bulunamadı.", null);

            // 4. Secilen veteriner bu klinikte mi calisiyor ve bu hizmeti verebiliyor mu?
            var veteriner = await _context.Veterinerler
                .Include(v => v.VeterinerHizmetler)
                .Include(v => v.Musaitlikler)
                .FirstOrDefaultAsync(v => v.Id == veterinerId);

            if (veteriner == null)
                return (false, "Seçilen veteriner hekim bulunamadı.", null);

            if (veteriner.KlinikId != hizmet.KlinikId)
                return (false, "Seçilen veteriner hekim bu klinikte görev yapmıyor.", null);

            if (!veteriner.VeterinerHizmetler.Any(vh => vh.HizmetId == hizmetId))
                return (false, "Seçilen veteriner hekim bu hizmeti vermemektedir.", null);

            // Hizmet suresini ekleyerek randevunun bitis saatini hesapliyoruz
            var bitisTarihSaati = baslangicTarihSaati.AddMinutes(hizmet.SureDakika);

            // Randevu gece yarisini asip ertesi gune tasmasin
            if (baslangicTarihSaati.Date != bitisTarihSaati.Date)
                return (false, "Randevu aynı gün içinde tamamlanmalıdır.", null);

            var baslangicSaati = baslangicTarihSaati.TimeOfDay;
            var bitisSaati = bitisTarihSaati.TimeOfDay;

            // 5. Secilen saat araligi klinigin acilis-kapanis saatleri icinde mi?
            if (baslangicSaati < hizmet.Klinik.AcilisSaati || bitisSaati > hizmet.Klinik.KapanisSaati)
                return (false, $"Seçilen saat kliniğin çalışma saatleri ({hizmet.Klinik.AcilisSaati:hh\\:mm} - {hizmet.Klinik.KapanisSaati:hh\\:mm}) dışındadır.", null);

            // 6. Veteriner hekim o gun ve saat araliginda musait mi?
            var gun = baslangicTarihSaati.DayOfWeek;
            bool musaitMi = veteriner.Musaitlikler.Any(m =>
                m.Gun == gun &&
                baslangicSaati >= m.BaslangicSaati &&
                bitisSaati <= m.BitisSaati);

            if (!musaitMi)
                return (false, "Seçilen veteriner hekim bu gün ve saat aralığında müsait değildir.", null);

            // 7. Veteriner icin hizmet suresi dahil cakisma kontrolu
            bool veterinerCakisiyorMu = await _context.Randevular.AnyAsync(r =>
                r.VeterinerId == veterinerId &&
                r.Durum != RandevuDurumu.IptalEdildi &&
                r.Durum != RandevuDurumu.Reddedildi &&
                (!haricRandevuId.HasValue || r.Id != haricRandevuId.Value) &&
                baslangicTarihSaati < r.BitisTarihSaati &&
                bitisTarihSaati > r.BaslangicTarihSaati);

            if (veterinerCakisiyorMu)
                return (false, "Seçilen veteriner hekimin bu saat aralığında başka bir randevusu bulunmaktadır.", null);

            // 8. Ayni evcil hayvan icin ayni saatte baska bir aktif randevu olmasin
            bool hayvanCakisiyorMu = await _context.Randevular.AnyAsync(r =>
                r.EvcilHayvanId == evcilHayvanId &&
                r.Durum != RandevuDurumu.IptalEdildi &&
                r.Durum != RandevuDurumu.Reddedildi &&
                (!haricRandevuId.HasValue || r.Id != haricRandevuId.Value) &&
                baslangicTarihSaati < r.BitisTarihSaati &&
                bitisTarihSaati > r.BaslangicTarihSaati);

            if (hayvanCakisiyorMu)
                return (false, "Bu evcil hayvanın seçilen saat aralığında zaten başka bir randevusu var.", null);

            return (true, string.Empty, hizmet);
        }
    }
}