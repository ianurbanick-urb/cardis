# CARDIS – DMS pro automotive

Webová aplikace typu dealer management system (DMS). ASP.NET Core MVC 
(Razor Views) + Entity Framework Core nad SQL Server.

## Struktura projektu
- Controllers/ – MVC controllery
- Models/ – EF entity (Address, Customer, CustomerSetup, NumberSeries, 
  NumberSeriesLine, ErrorViewModel)
- Data/ – CardisDbContext
- Services/ – business logika (např. NumberSeriesService)
- ViewModels/ – view modely pro views (např. CustomerCardViewModel)
- Views/ – Razor views
- wwwroot/ – statické soubory

## Konvence
- Namespace root: CARDIS (CARDIS.Controllers, CARDIS.Models, CARDIS.Data...)
- DbContext se injektuje jako CardisDbContext přes DI, services stejně
  (viz CustomersController jako referenční vzor)
- Async metody (Task<IActionResult>), EF dotazy přes async (ToListAsync 
  apod.)
- [DOPLNIT: konvence pojmenování tabulek/sloupců, validace 
  (DataAnnotations/FluentValidation?), nullable reference types 
  zapnuté/vypnuté, logování]

## Práce s DB
- Migrace přes `dotnet ef migrations add <Nazev>`
- Update databáze přes `dotnet ef database update`
- [DOPLNIT: connection string umístění – appsettings.json / 
  appsettings.Development.json]

## Stav modulů
- Hotovo: Adresy (Address), Zákazníci (Customer) – viz CustomersController 
  jako vzorový CRUD pattern
- Plánováno: vozidla, servisní zakázky, sklad náhradních dílů, obchodní 
  případy

## Při přidávání nového modulu
Drž se stejného patternu jako u Customer: entita v Models/, DbContext 
DbSet, migrace, controller s async CRUD akcemi, ViewModel pokud view 
potřebuje jiná data než entita, Razor views ve stylu existujících.