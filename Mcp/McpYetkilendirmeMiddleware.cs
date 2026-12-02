using System.Security.Claims;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using VetKlinikSistemi.Data;
using VetKlinikSistemi.Models.Entities;

namespace VetKlinikSistemi.Mcp
{
    // /mcp ucuna gelen tum isteklerde kullanicinin McpApiToken anahtarini dogrulayan ara yazilim (middleware).
    // Token yoksa veya gecersizse istegi durdurur ve 401 Yetkisiz hatasi doner.
    public class McpYetkilendirmeMiddleware
    {
        private readonly RequestDelegate _next;

        public McpYetkilendirmeMiddleware(RequestDelegate next)
        {
            _next = next;
        }

        // Her HTTP isteginde otomatik olarak calisir
        public async Task InvokeAsync(
            HttpContext context,
            UygulamaDbContext dbContext,
            UserManager<Kullanici> userManager)
        {
            // Sadece /mcp ile baslayan istekleri kontrol ediyoruz, MVC ve REST API sayfalarina karismiyoruz
            if (!context.Request.Path.StartsWithSegments("/mcp"))
            {
                await _next(context);
                return;
            }

            // Tarayici tabanli araclarin (ornek: MCP Inspector) on kontrol (CORS OPTIONS) isteklerine izin ver
            if (HttpMethods.IsOptions(context.Request.Method))
            {
                await _next(context);
                return;
            }

            // Istek basligindan (Header) Authorization bilgisini okuyoruz
            // Beklenen format: Authorization: Bearer <kullanicinin_tokeni>
            var authBasligi = context.Request.Headers.Authorization.FirstOrDefault();

            if (string.IsNullOrWhiteSpace(authBasligi) ||
                !authBasligi.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/json; charset=utf-8";
                await context.Response.WriteAsync(
                    "{\"hata\": \"MCP erisimi icin Authorization: Bearer <McpApiToken> basligi zorunludur.\"}");
                return;
            }

            // "Bearer " kismini atip sadece token metnini aliyoruz
            var gelenToken = authBasligi.Substring("Bearer ".Length).Trim();

            if (string.IsNullOrWhiteSpace(gelenToken))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/json; charset=utf-8";
                await context.Response.WriteAsync("{\"hata\": \"Gecersiz veya bos MCP API anahtari.\"}");
                return;
            }

            // Veritabaninda bu McpApiToken degerine sahip kullaniciyi ariyoruz
            var kullanici = await dbContext.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(k => k.McpApiToken == gelenToken);

            if (kullanici == null)
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                context.Response.ContentType = "application/json; charset=utf-8";
                await context.Response.WriteAsync("{\"hata\": \"MCP API anahtari dogrulanamadi. Profil sayfanizdan gecerli bir anahtar olusturun.\"}");
                return;
            }

            // Kullanicinin rollerini (Admin, Veteriner, Uye) cekiyoruz
            var roller = await userManager.GetRolesAsync(kullanici);

            // Dogrulanan kullanicinin kimlik bilgilerini (Claims) olusturup HttpContext.User icine yerlestiriyoruz
            // Boylece MCP araclari sadece bu kullanicinin kendi verilerine erisebilecek
            var talepler = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, kullanici.Id),
                new Claim(ClaimTypes.Email, kullanici.Email ?? string.Empty),
                new Claim(ClaimTypes.Name, $"{kullanici.Ad} {kullanici.Soyad}")
            };

            foreach (var rol in roller)
            {
                talepler.Add(new Claim(ClaimTypes.Role, rol));
            }

            var kimlik = new ClaimsIdentity(talepler, "McpBearer");
            context.User = new ClaimsPrincipal(kimlik);

            // Dogrulama basarili, istegi MCP sunucusuna ilet
            await _next(context);
        }
    }
}