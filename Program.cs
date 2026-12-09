using System.Globalization;
using CARDIS.Data;
using CARDIS.Services;
using Microsoft.EntityFrameworkCore;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.DefaultThreadCurrentUICulture = CultureInfo.InvariantCulture;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.AddDbContext<CardisDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("CardisDb")));
builder.Services.AddHttpClient<AresService>();
builder.Services.AddScoped<NumberSeriesService>();
builder.Services.AddScoped<SalesInvoicePostingService>();
builder.Services.AddScoped<PurchaseInvoicePostingService>();
builder.Services.AddScoped<PurchaseReceiptPostingService>();
builder.Services.AddScoped<ServiceInvoicePostingService>();

// The application frame: who the user is (a dev cookie until there is a login) and the
// widgets the home feed is assembled from. Each widget is registered under IHomeWidget;
// which of them a role actually sees comes from Role_Home_Widget in the DB.
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentRoleService, CookieCurrentRoleService>();
builder.Services.AddScoped<HomeFeedService>();
builder.Services.AddScoped<SalesOpenLineProvider>();
builder.Services.AddScoped<IHomeWidget, PurchaseAwaitingReceiptWidget>();
builder.Services.AddScoped<IHomeWidget, PurchaseReceivedWidget>();
builder.Services.AddScoped<IHomeWidget, PurchaseOverdueWidget>();
builder.Services.AddScoped<IHomeWidget, SalesReadyWidget>();
builder.Services.AddScoped<IHomeWidget, SalesWaitingWidget>();
builder.Services.AddScoped<IHomeWidget, SalesOverdueWidget>();
builder.Services.AddScoped<IHomeWidget, ServicePlaceholderWidget>();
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

app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();


app.Run();
