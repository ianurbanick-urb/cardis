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
- Nullable reference types: zapnuté (`<Nullable>enable</Nullable>` v 
  CARDIS.csproj). Povinná pole jako non-nullable s výchozí hodnotou 
  (`= ""`), nepovinná jako `string?`/`int?`/`decimal?` atd.
- Validace: DataAnnotations na entitách (`[Required]`, `[StringLength(n)]`, 
  `[Key]`), žádná FluentValidation. Kontrola v controllerech přes 
  `ModelState.IsValid` (viz MakesController, VendorsController, 
  VehiclesController, PurchaseHeadersController).
- Mapování na tabulky přes `[Table("Nazev_Tabulky")]`, DbSet v 
  CardisDbContext má vždy anglický plurál (`Vendors`, `Vehicles`...), 
  bez ohledu na to, jak se jmenuje tabulka v DB.
- Vztahy (FK) se nekonfigurují konvencí, ale explicitně v 
  `OnModelCreating` přes `HasOne/WithMany/HasForeignKey/HasPrincipalKey` 
  – typicky FK je kód (string), ne surrogate ID, takže je potřeba i 
  `HasPrincipalKey`.
- Pojmenování sloupců/vlastností je jedno pravidlo, ne dvě: **property 
  = přesný název pole z Business Central/NAV, mezera nahrazena 
  podtržítkem** (`Vendor_No`, `Location_Code`, `Posting_Date`). Pole, 
  jejichž BC název je jedno slovo, tak vyjdou jako obyčejný PascalCase 
  bez podtržítka (`Code`, `Description`, `Type`) – nejde o výjimku, jen 
  o důsledek stejného pravidla. Pole zakončená v BC tečkou (`"No."`) 
  mají v C# koncové podtržítko (`No_`), a to i tam, kde by to jinak 
  nebylo nutné (viz `Vendor.No_`) – kvůli konzistenci se všemi ostatními 
  `No_` poli.
  - Entity, které nemají žádný přímý protějšek v BC (typicky `Address` 
    jako sdílená adresní entita napojená přes `AddressLink`) – použij 
    běžný idiomatický PascalCase bez podtržítek.
  - Do 2026-08 byla část staršího kódu (Address, lookup tabulky jako 
    Country/Language/PaymentTerm/VatGroup..., AddressLink, CustomerType, 
    Make, Vendor.No) v nekonzistentním lowercase snake_case stylu 
    (`code`, `address_id`, `country_code`...). Toto bylo narovnáno na 
    výše uvedené pravidlo. Při psaní nové entity už touto fází neprocházej 
    – rovnou pojmenovávej podle pravidla výše.
- Logování: není zavedené žádné (žádný `ILogger`/`_logger` v 
  Controllers/Services). Pokud se přidává, použij vestavěné 
  `ILogger<T>` přes DI, žádný externí logovací framework.

## Číselníková pole (našeptávač)
Pole, za kterým je číselník, se nikdy nedělá jako `<select>`, ale jako
textový input s našeptáváním z nativního `<datalist>`:
```
<input asp-for="Location_Code" class="form-control"
       list="locationOptions" autocomplete="off" />
<span asp-validation-for="Location_Code" class="text-danger"></span>
```
- Jeden `<datalist>` na číselník, vyrendrovaný v dané view jednou a
  sdílený všemi poli, která z něj čtou (viz blok `cardLookups` na konci
  karty). `value` je kód, který se do pole propíše, text option je popis
  vedle něj – proto `SelectList` plní Value = kód a Text = samotný popis
  (ne slepené „kód - popis“).
- Žádná externí JS knihovna; stejný pattern, jaký má odjakživa PSČ na
  kartě zákazníka.
- Protože do pole jde napsat cokoli, **každý odeslaný kód se na serveru
  kontroluje a normalizuje** přes `Controllers/LookupFields.cs`:
  `this.ResolveOrInvalidAsync(...)` pro pole view modelu (chyba se
  objeví u pole přes ModelState) a `LookupFields.ResolveAsync(...)` tam,
  kde se akce vrací redirectem (řádky dokladu – chyba jde do
  `TempData["PostError"]`). Zadané „item001“ se uloží jako „ITEM001“.
- Výjimka: PSČ na kartě zákazníka/dodavatele se nevaliduje, protože
  chybějící PSČ se z napsané hodnoty zakládá (`EnsurePostCodeExistsAsync`).

## Doklady (Purchase/Sales/Service)
Všechny doklady (Quote / Order / Invoice / Credit Memo, nákupní i 
prodejní) jdou podle jedné předlohy – Purchase Order, viz 
`Views/PurchaseHeaders/Card.cshtml`:
- `Document_Type` se nikde nezobrazuje, jde jen skrytým polem a jako 
  popisek dokladu v nadpisu (`Purchase Order PO00005`). Identifikuje 
  doklad vždy viditelné `No.`, které je readonly.
- Nový doklad vzniká akcí `New(documentType)` – typ přichází z routy, 
  číslo se přidělí z No. Series a hned se zakládá draft, takže karta 
  nikdy neexistuje bez čísla. `Card` POST už jen edituje existující 
  záznam.
- Seznam (`Index`) nemá sloupec Type; filtrovaný seznam má jedno 
  tlačítko „New <typ>“, nefiltrovaný jedno na každý typ.
- Karta má sekce General / (Vendor|Customer) / Posting / Lines ve 
  stejném pořadí a se stejnými labely v obou modulech.
- Mřížka řádků má v obou modulech stejné sloupce včetně Unit of 
  Measure (dotahuje se z Base Unit of Measure položky) a Amount 
  Incl. VAT, která se na řádek ukládá, ne počítá ve view. Řádky 
  založené před migrací 010 ji mají NULL, takže view i součty 
  hlavičky mají fallback na výpočet z VAT %.

Servisní doklady (`ServiceHeadersController`, `Service_Header` / 
`Service_Line`, migrace 011) jdou podle stejné předlohy jako 
prodejní – stejné sekce karty, stejná mřížka řádků, skrytý 
`Document_Type`, `No.` vždy vidět, Quote → Order → Invoice a Post 
pro Invoice / Credit Memo. Rozdíly proti prodeji: 
- Hlavička má navíc **VIN** – servisované vozidlo, našeptávač nad 
  tabulkou Vehicle, FK na `Vehicle(VIN)`, vedle něj readonly popis 
  vozidla. Přenáší se konverzemi i do `Posted_Service_Header`. 
- Řádek nemá typ Vehicle (vozidlo patří dokladu, ne řádku), typy 
  jsou Item / Labor / Account / Comment. 
- Účtuje `ServiceInvoicePostingService` – kopie prodejní; zápisy do 
  GL nesou `Document_Type` „Service Invoice“ / „Service Credit 
  Memo“ a nic neoznačuje vozidlo jako prodané. 
- Labor má (od migrace 012) vlastní Product Group, takže se na 
  řádek dotahuje sama, stejně jako u položky z `Item.Product_Group` 
  – ručně se vyplňuje jen tam, kde má řádek jít na jiný účet 
  tržeb. Labor bez vyplněné Product Group se chová jako dřív: 
  účtování skončí „chybí Product Group Code, nelze určit účet 
  tržeb“. 
- No. Series: registry SERVICE_QUOTE / SERVICE_ORDER / 
  SERVICE_INVOICE / SERVICE_CREDIT_MEMO (`NoSeriesRegisters`, modul 
  „Service“) – bez nastavené řady se doklad nezaloží a seznam to 
  řekne chybovou hláškou. 

## Práce s DB
- Migrace přes `dotnet ef migrations add <Nazev>`
- Update databáze přes `dotnet ef database update`
- Connection string: klíč `ConnectionStrings:CardisDb`, definovaný v 
  `appsettings.Development.json` (v `appsettings.json` chybí – 
  produkční hodnotu je potřeba doplnit při nasazení). Program.cs ho 
  čte přes `builder.Configuration.GetConnectionString("CardisDb")` a 
  registruje `CardisDbContext` s `UseSqlServer`.

## Stav modulů
- Hotovo: Adresy (Address), Zákazníci (Customer) – viz CustomersController 
  jako vzorový CRUD pattern
- Plánováno: sklad náhradních dílů, obchodní případy

## Při přidávání nového modulu
Drž se stejného patternu jako u Customer: entita v Models/, DbContext 
DbSet, migrace, controller s async CRUD akcemi, ViewModel pokud view 
potřebuje jiná data než entita, Razor views ve stylu existujících.