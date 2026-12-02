using VetKlinikSistemi.Mcp;
using VetKlinikSistemi.Services.Interfaces;
using VetKlinikSistemi.Services.Implementations;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using VetKlinikSistemi.Data;
using VetKlinikSistemi.Models.Entities;

var builder = WebApplication.CreateBuilder(args);

// MVC servisleri
builder.Services.AddControllersWithViews();

// MCP araclarinin aktif kullanici kimligine erisebilmesi icin HttpContextAccessor kaydi
builder.Services.AddHttpContextAccessor();

// MCP Inspector gibi tarayici tabanli istemcilerin /mcp ucuna baglanabilmesi icin CORS ayari
builder.Services.AddCors(options =>
{
    options.AddPolicy("McpInspectorPolitikasi", policy =>
    {
        policy.AllowAnyOrigin()
              .AllowAnyHeader()
              .AllowAnyMethod()
              .WithExposedHeaders("Mcp-Session-Id");
    });
});

// Resmi MCP sunucusu kaydi (HTTP tasima katmani ve bu projedeki MCP araclari)
builder.Services.AddMcpServer()
    .WithHttpTransport()
    .WithToolsFromAssembly();

// Ortak servis katmani kayitlari (MVC, REST API ve MCP bunlari kullanacak)
builder.Services.AddScoped<IKlinikServisi, KlinikServisi>();
builder.Services.AddScoped<IHizmetServisi, HizmetServisi>();
builder.Services.AddScoped<IVeterinerServisi, VeterinerServisi>();
builder.Services.AddScoped<IEvcilHayvanServisi, EvcilHayvanServisi>();
builder.Services.AddScoped<IAsiKaydiServisi, AsiKaydiServisi>();
builder.Services.AddScoped<IRandevuServisi, RandevuServisi>();
builder.Services.AddScoped<IRaporServisi, RaporServisi>();

// Veritabani baglantisi (User Secrets uzerinden okunur)
builder.Services.AddDbContext<UygulamaDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// ASP.NET Core Identity ve rol yapilandirmasi
builder.Services.AddIdentity<Kullanici, IdentityRole>(options =>
{
    // Odevdeki "sau" sifresinin kabul edilmesi icin sifre kurallari esnetildi
    options.Password.RequiredLength = 3;
    options.Password.RequireDigit = false;
    options.Password.RequireLowercase = false;
    options.Password.RequireUppercase = false;
    options.Password.RequireNonAlphanumeric = false;

    options.User.RequireUniqueEmail = true;
})
.AddEntityFrameworkStores<UygulamaDbContext>()
.AddDefaultTokenProviders();

// Giris yapilmadiginda veya yetki yetmediginde yonlendirilecek sayfalar
// API isteklerinde HTML sayfasina yonlendirmek yerine dogru HTTP kodlari (401/403) donulur
builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/Hesap/GirisYap";
    options.LogoutPath = "/Hesap/CikisYap";
    options.AccessDeniedPath = "/Hesap/YetkisizErisim";

    options.Events.OnRedirectToLogin = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        }

        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };

    options.Events.OnRedirectToAccessDenied = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }

        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };
});

var app = builder.Build();

// Uygulama baslarken rolleri, admin hesabini ve temel verileri olustur
await VeriBaslatici.BaslatAsync(app.Services);

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

// MCP Inspector tarayici istekleri icin CORS politikasini devreye al
app.UseCors("McpInspectorPolitikasi");



// Kimlik dogrulama (Authentication) mutlaka yetkilendirmeden (Authorization) once gelmeli
app.UseAuthentication();

// /mcp isteklerinde Authorization: Bearer <McpApiToken> kontrolu yapar
app.UseMiddleware<McpYetkilendirmeMiddleware>();

app.UseAuthorization();



// MCP sunucusu uc noktasi
app.MapMcp("/mcp");
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();