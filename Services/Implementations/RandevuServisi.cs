using Microsoft.EntityFrameworkCore;
using VetKlinikSistemi.Data;
using VetKlinikSistemi.Models.Entities;
using VetKlinikSistemi.Models.ViewModels;
using VetKlinikSistemi.Services.Interfaces;

namespace VetKlinikSistemi.Services.Implementations
{
    // Randevu motoru: bos saat hesaplama, sure dahil cakisma kontrolu ve CRUD islemleri
    public class RandevuServisi : IRandevuServisi
    {
        private readonly UygulamaDbContext _context;

        public RandevuServisi(UygulamaDbContext context)
        {
            _context = context;
        }

        // Secilen hizmet ve tarih icin tum uygun veteriner ve saat dilimlerini hesaplar
        public async Task<List<UygunSaatSlotuViewModel>> UygunSaatleriGetirAsync(
            int hizmetId,
            DateOnly tarih,
            int? haricRandevuId = null)
        {
            var sonuc = new List<UygunSaatSlotuViewModel>();

            // Gecmis bir gun secildiyse hic bos saat donme
            if (tarih < DateOnly.FromDateTime(DateTime.Today))
                return sonuc;

            // Hizmeti ve bagli oldugu klinigi cek
            var hizmet = await _context.Hizmetler
                .Include(h => h.Klinik)
                .FirstOrDefaultAsync(h => h.Id == hizmetId);

            if (hizmet == null || hizmet.Klinik == null)
                return sonuc;

            var gun = tarih.DayOfWeek;
            var gunBaslangici = tarih.ToDateTime(TimeOnly.MinValue);
            var gunBitisi = gunBaslangici.AddDays(1);

            // Bu hizmeti verebilen ve ayni klinikte calisan veterinerleri, o gunun musaitlikleriyle cek
            var veterinerler = await _context.Veterinerler
                .Include(v => v.Musaitlikler)
                .Where(v => v.KlinikId == hizmet.KlinikId &&
                            v.VeterinerHizmetler.Any(vh => vh.HizmetId == hizmetId))
                .OrderBy(v => v.AdSoyad)
                .ToListAsync();

            if (!veterinerler.Any())
                return sonuc;

            var veterinerIdleri = veterinerler.Select(v => v.Id).ToList();

            // O gun icindeki aktif randevulari cek (IptalEdildi ve Reddedildi olanlar saati mesgul etmez)
            var aktifRandevular = await _context.Randevular
                .Where(r => veterinerIdleri.Contains(r.VeterinerId) &&
                            r.BaslangicTarihSaati >= gunBaslangici &&
                            r.BaslangicTarihSaati < gunBitisi &&
                            r.Durum != RandevuDurumu.IptalEdildi &&
                            r.Durum != RandevuDurumu.Reddedildi &&
                            (!haricRandevuId.HasValue || r.Id != haricRandevuId.Value))
                .ToListAsync();

            // Slotlari kac dakikalik adimlarla tarayacagimiz (hizmet kisa ise 15 dk, degilse 30 dk)
            int adimDakika = hizmet.SureDakika < 30 ? 15 : 30;
            var simdi = DateTime.Now;

            foreach (var vet in veterinerler)
            {
                // Veterinerin o gunku calisma araliklarini al
                var gunlukMusaitlikler = vet.Musaitlikler
                    .Where(m => m.Gun == gun)
                    .OrderBy(m => m.BaslangicSaati)
                    .ToList();

                var vetRandevulari = aktifRandevular
                    .Where(r => r.VeterinerId == vet.Id)
                    .ToList();

                foreach (var musaitlik in gunlukMusaitlikler)
                {
                    // Hem klinigin hem veterinerin acik oldugu ortak zaman araligini bul
                    var baslangic = musaitlik.BaslangicSaati > hizmet.Klinik.AcilisSaati
                        ? musaitlik.BaslangicSaati
                        : hizmet.Klinik.AcilisSaati;

                    var bitis = musaitlik.BitisSaati < hizmet.Klinik.KapanisSaati
                        ? musaitlik.BitisSaati
                        : hizmet.Klinik.KapanisSaati;

                    var mevcutSaat = baslangic;

                    // Hizmetin suresi eklendiginde bitis saatini asmiyorsa kontrol et
                    while (mevcutSaat.Add(TimeSpan.FromMinutes(hizmet.SureDakika)) <= bitis)
                    {
                        var slotBaslangic = tarih.ToDateTime(TimeOnly.FromTimeSpan(mevcutSaat));
                        var slotBitis = slotBaslangic.AddMinutes(hizmet.SureDakika);

                        // Bugun secildiyse gecmis saatleri atla
                        if (slotBaslangic > simdi)
                        {
                            // Cakisma formulu: YeniBaslangic < MevcutBitis VE YeniBitis > MevcutBaslangic
                            bool cakisiyorMu = vetRandevulari.Any(r =>
                                slotBaslangic < r.BitisTarihSaati &&
                                slotBitis > r.BaslangicTarihSaati);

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

                        mevcutSaat = mevcutSaat.Add(TimeSpan.FromMinutes(adimDakika));
                    }
                }
            }

            return sonuc
                .OrderBy(s => s.BaslangicSaati)
                .ThenBy(s => s.VeterinerAdSoyad)
                .ToList();
        }

        // Yeni randevu olusturur ve tum is kurallarini sunucu tarafinda dogrular
        public async Task<(bool Basarili, string Mesaj, Randevu? Randevu)> RandevuOlusturAsync(
            string kullaniciId,
            bool adminMi,
            int evcilHayvanId,
            int hizmetId,
            int veterinerId,
            DateTime baslangicTarihSaati)
        {
            // Ortak dogrulama ve cakisma kontrolunu calistir
            var kontrol = await RandevuKurallariniKontrolEtAsync(
                kullaniciId, adminMi, evcilHayvanId, hizmetId, veterinerId, baslangicTarihSaati, null);

            if (!kontrol.Basarili || kontrol.Hizmet == null)
                return (false, kontrol.Mesaj, null);

            var yeniRandevu = new Randevu
            {
                EvcilHayvanId = evcilHayvanId,
                VeterinerId = veterinerId,
                HizmetId = hizmetId,
                KlinikId = kontrol.Hizmet.KlinikId,
                BaslangicTarihSaati = baslangicTarihSaati,
                BitisTarihSaati = baslangicTarihSaati.AddMinutes(kontrol.Hizmet.SureDakika),
                // Hizmet fiyati veya suresi ileride degisse bile randevu anindaki degeri sabitliyoruz
                SureDakika = kontrol.Hizmet.SureDakika,
                Ucret = kontrol.Hizmet.Ucret,
                Durum = RandevuDurumu.Bekliyor,
                OlusturulmaTarihi = DateTime.Now
            };

            _context.Randevular.Add(yeniRandevu);
            await _context.SaveChangesAsync();

            return (true, "Randevunuz başarıyla oluşturuldu. Onay bekleniyor.", yeniRandevu);
        }

        // Bekliyor durumundaki bir randevuyu gunceller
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

            // IDOR korumasi: Uye sadece kendi hayvanina ait randevuyu guncelleyebilir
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

        // Kullanicinin (veya Admin'in) randevularini en yeniden eskiye listeler
        public async Task<List<Randevu>> KullaniciRandevulariniGetirAsync(string kullaniciId, bool adminMi)
        {
            var sorgu = _context.Randevular
                .Include(r => r.EvcilHayvan)
                    .ThenInclude(e => e!.Sahip)
                .Include(r => r.Veteriner)
                .Include(r => r.Hizmet)
                .Include(r => r.Klinik)
                .AsQueryable();

            if (!adminMi)
            {
                sorgu = sorgu.Where(r => r.EvcilHayvan != null && r.EvcilHayvan.SahipId == kullaniciId);
            }

            return await sorgu
                .OrderByDescending(r => r.BaslangicTarihSaati)
                .ToListAsync();
        }

        // Tek randevu detayini yetki kontroluyle getirir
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

            // IDOR korumasi: Baskasinin randevusunu gormeyi engelle
            if (!adminMi && randevu.EvcilHayvan?.SahipId != kullaniciId)
                return null;

            return randevu;
        }

        // Randevuyu iptal durumuna ceker
        public async Task<(bool Basarili, string Mesaj)> RandevuIptalEtAsync(int randevuId, string kullaniciId, bool adminMi)
        {
            var randevu = await _context.Randevular
                .Include(r => r.EvcilHayvan)
                .FirstOrDefaultAsync(r => r.Id == randevuId);

            if (randevu == null)
                return (false, "Randevu bulunamadı.");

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

        // Randevuyu veritabanindan tamamen siler
        public async Task<(bool Basarili, string Mesaj)> RandevuSilAsync(int randevuId, string kullaniciId, bool adminMi)
        {
            var randevu = await _context.Randevular
                .Include(r => r.EvcilHayvan)
                .FirstOrDefaultAsync(r => r.Id == randevuId);

            if (randevu == null)
                return (false, "Silinecek randevu bulunamadı.");

            if (!adminMi && randevu.EvcilHayvan?.SahipId != kullaniciId)
                return (false, "Bu randevuyu silme yetkiniz yok.");

            if (!adminMi && (randevu.Durum == RandevuDurumu.Onaylandi || randevu.Durum == RandevuDurumu.Tamamlandi))
                return (false, "Onaylanmış veya tamamlanmış randevular silinemez.");

            _context.Randevular.Remove(randevu);
            await _context.SaveChangesAsync();

            return (true, "Randevu kaydı silindi.");
        }

        // Olusturma ve guncellemede ortak kullanilan tum is kurallari burada kontrol edilir
        private async Task<(bool Basarili, string Mesaj, Hizmet? Hizmet)> RandevuKurallariniKontrolEtAsync(
            string kullaniciId,
            bool adminMi,
            int evcilHayvanId,
            int hizmetId,
            int veterinerId,
            DateTime baslangicTarihSaati,
            int? haricRandevuId)
        {
            // 1. Gecmis tarih kontrolu
            if (baslangicTarihSaati <= DateTime.Now)
                return (false, "Geçmiş bir tarih veya saate randevu alınamaz.", null);

            // 2. Evcil hayvan var mi ve kullaniciya mi ait? (IDOR korumasi)
            var hayvan = await _context.EvcilHayvanlar.FirstOrDefaultAsync(e => e.Id == evcilHayvanId);
            if (hayvan == null)
                return (false, "Seçilen evcil hayvan bulunamadı.", null);

            if (!adminMi && hayvan.SahipId != kullaniciId)
                return (false, "Sadece kendi evcil hayvanlarınız için randevu alabilirsiniz.", null);

            // 3. Hizmet ve klinik kontrolu
            var hizmet = await _context.Hizmetler
                .Include(h => h.Klinik)
                .FirstOrDefaultAsync(h => h.Id == hizmetId);

            if (hizmet == null || hizmet.Klinik == null)
                return (false, "Seçilen hizmet bulunamadı.", null);

            // 4. Veteriner kontrolu (ayni klinikte mi ve bu hizmeti veriyor mu?)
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

            var bitisTarihSaati = baslangicTarihSaati.AddMinutes(hizmet.SureDakika);

            // Randevu ertesi gune tasmasin
            if (baslangicTarihSaati.Date != bitisTarihSaati.Date)
                return (false, "Randevu aynı gün içinde tamamlanmalıdır.", null);

            var baslangicSaati = baslangicTarihSaati.TimeOfDay;
            var bitisSaati = bitisTarihSaati.TimeOfDay;

            // 5. Klinik calisma saatleri kontrolu
            if (baslangicSaati < hizmet.Klinik.AcilisSaati || bitisSaati > hizmet.Klinik.KapanisSaati)
                return (false, $"Seçilen saat kliniğin çalışma saatleri ({hizmet.Klinik.AcilisSaati:hh\\:mm} - {hizmet.Klinik.KapanisSaati:hh\\:mm}) dışındadır.", null);

            // 6. Veterinerin o gunku musaitlik saatleri kontrolu
            var gun = baslangicTarihSaati.DayOfWeek;
            bool musaitMi = veteriner.Musaitlikler.Any(m =>
                m.Gun == gun &&
                baslangicSaati >= m.BaslangicSaati &&
                bitisSaati <= m.BitisSaati);

            if (!musaitMi)
                return (false, "Seçilen veteriner hekim bu gün ve saat aralığında müsait değildir.", null);

            // 7. Veteriner icin sure dahil cakisma kontrolu
            bool veterinerCakisiyorMu = await _context.Randevular.AnyAsync(r =>
                r.VeterinerId == veterinerId &&
                r.Durum != RandevuDurumu.IptalEdildi &&
                r.Durum != RandevuDurumu.Reddedildi &&
                (!haricRandevuId.HasValue || r.Id != haricRandevuId.Value) &&
                baslangicTarihSaati < r.BitisTarihSaati &&
                bitisTarihSaati > r.BaslangicTarihSaati);

            if (veterinerCakisiyorMu)
                return (false, "Seçilen veteriner hekimin bu saat aralığında başka bir randevusu bulunmaktadır.", null);

            // 8. Ayni evcil hayvan icin ayni saatte baska randevu olmasin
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