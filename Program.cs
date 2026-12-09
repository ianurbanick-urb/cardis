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
