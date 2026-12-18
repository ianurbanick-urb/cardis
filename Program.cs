using System.Globalization;
using CARDIS.Authorization;
using CARDIS.Data;
using CARDIS.Models;
using CARDIS.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.AddDbContext<CardisDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("CardisDb")));
// ARES answers a well-formed query in well under a second, so ten is already generous;
// HttpClient's own default is 100 s, long enough that a user pressing "Load from ARES"
// would give up before it did. A plain client name, and nothing identifying, is what a
// public register should be told about who is asking.
builder.Services.AddHttpClient<AresService>(client =>
{
    client.Timeout = TimeSpan.FromSeconds(10);
    client.DefaultRequestHeaders.UserAgent.ParseAdd("CARDIS/1.0");
    client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
});
builder.Services.AddScoped<NumberSeriesService>();
builder.Services.AddScoped<SalesInvoicePostingService>();
builder.Services.AddScoped<PurchaseInvoicePostingService>();
builder.Services.AddScoped<PurchaseReceiptPostingService>();
builder.Services.AddScoped<SalesShipmentPostingService>();
builder.Services.AddScoped<LookupService>();
builder.Services.AddScoped<IDocumentDefaultsService, DocumentDefaultsService>();
builder.Services.AddScoped<IItemPriceCalcService, ItemPriceCalcService>();
builder.Services.AddScoped<ILinePriceService, LinePriceService>();
builder.Services.AddScoped<IMasterDefaultsService, MasterDefaultsService>();
builder.Services.AddScoped<IItemFromMasterService, ItemFromMasterService>();
builder.Services.AddScoped<ServiceInvoicePostingService>();
builder.Services.AddScoped<IRequirementWorksheetService, RequirementWorksheetService>();
builder.Services.AddScoped<IRequirementWorksheetProcessingService, RequirementWorksheetProcessingService>();
builder.Services.AddScoped<IPurchaseReceiptInvoicingService, PurchaseReceiptInvoicingService>();
builder.Services.AddScoped<IReservationService, ReservationService>();
builder.Services.AddScoped<IReservationChainService, ReservationChainService>();
builder.Services.AddScoped<IReservationCoverageService, ReservationCoverageService>();
builder.Services.AddScoped<IDeletionGuard, DeletionGuard>();
builder.Services.AddScoped<ICompanyInfoService, CompanyInfoService>();

// Sign-in. Identity carries the accounts and the password hashes only - what a user may do is
// in the CARDIS tables (Role, User_Role, Permission, Role_Permission, User_Permission), so
// AddIdentityCore is used without any Identity role store.
builder.Services.AddIdentityCore<ApplicationUser>(options =>
{
    options.User.RequireUniqueEmail = false;
    options.Password.RequiredLength = 8;
    options.Password.RequireNonAlphanumeric = false;

    // A handful of wrong passwords locks the account for a quarter of an hour.
    options.Lockout.AllowedForNewUsers = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
})
    .AddEntityFrameworkStores<CardisDbContext>()
    .AddSignInManager()
    .AddDefaultTokenProviders();

builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme)
    .AddCookie(IdentityConstants.ApplicationScheme, options =>
    {
        options.LoginPath = "/Account/Login";
        options.LogoutPath = "/Account/Logout";
        options.AccessDeniedPath = "/Account/Denied";
        options.ExpireTimeSpan = TimeSpan.FromHours(10);
        options.SlidingExpiration = true;
        options.Cookie.Name = "cardis_auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
    })
    // Prepared for signing in with an external account; no provider is wired up yet.
    .AddCardisExternalSignIn(builder.Configuration);

// Every page needs a signed-in user unless it says otherwise with [AllowAnonymous]; the rights
// on top of that come from [HasPermission], whose policies are made on demand.
builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
builder.Services.AddScoped<IAuthorizationHandler, PermissionAuthorizationHandler>();

// The application frame: who the user is, what they may do, and the widgets the home feed is
// assembled from. Each widget is registered under IHomeWidget; which of them a role actually
// sees comes from Role_Home_Widget in the DB.
builder.Services.AddHttpContextAccessor();
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<PermissionService>();
builder.Services.AddScoped<ICurrentUserService, CurrentUserService>();
builder.Services.AddScoped<ICurrentRoleService>(services => services.GetRequiredService<ICurrentUserService>());
builder.Services.AddScoped<AuditLogService>();
builder.Services.AddScoped<HomeFeedService>();
builder.Services.AddScoped<SalesOpenLineProvider>();
builder.Services.AddScoped<IHomeWidget, PurchaseAwaitingReceiptWidget>();
builder.Services.AddScoped<IHomeWidget, PurchaseReceivedWidget>();
builder.Services.AddScoped<IHomeWidget, PurchaseOverdueWidget>();
builder.Services.AddScoped<IHomeWidget, SalesReadyWidget>();
builder.Services.AddScoped<IHomeWidget, SalesWaitingWidget>();
builder.Services.AddScoped<IHomeWidget, SalesOverdueWidget>();
builder.Services.AddScoped<IHomeWidget, SalesShippedWidget>();
builder.Services.AddScoped<IHomeWidget, ServicePlaceholderWidget>();

// Session, for the handful of places where a page has to remember what the user was last
// looking at - the requirement worksheet's filters. Nothing that matters is kept here: a
// session that expires costs the user a filter, not data.
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.Cookie.Name = "cardis_session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.IsEssential = true;
    options.IdleTimeout = TimeSpan.FromHours(8);
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseSession();

app.UseAuthentication();
app.UseAuthorization();

// A user whose password was reset gets no further than the change-password page.
app.UseMustChangePassword();

// Styles and scripts have to load before anyone is signed in, or the login page arrives
// unstyled - the fallback policy would otherwise send even CSS to the login page.
app.MapStaticAssets().AllowAnonymous();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();

// A database without users cannot be signed into, so the first administrator is created from
// configuration. Nothing happens once a user exists.
await IdentitySeeder.SeedAdministratorAsync(
    app.Services,
    app.Configuration,
    app.Services.GetRequiredService<ILoggerFactory>().CreateLogger("Seed"));

app.Run();
