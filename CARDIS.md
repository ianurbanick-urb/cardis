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

## Příjem zboží (Order → Receipt → Invoice) 
Fyzický příjem je oddělený od faktury dodavatele (skript 013): 
- **Sklad se plní při příjmu**, ne při fakturaci. 
  `PurchaseReceiptPostingService` zapíše `Purchase_Receipt_Header` / 
  `Purchase_Receipt_Line` a otevřené vrstvy do `Item_Ledger_Entry` 
  (`Document_No` = Receipt_No, `Document_Line_No` = řádek příjmu, 
  `Receipt_No`). **Do GL se při příjmu nezapisuje nic** – účtuje se 
  až faktura. 
- Příjmem se zpracovávají jen řádky `Type = 'Item'` s položkou 
  `Item_Type = 'Inventory'`. Account se fakturuje přímo, Model 
  (vozidla) má vlastní tok. 
- Řádek objednávky nese BC tracking: `Quantity_Received`, 
  `Qty_to_Receive`, `Qty_Rcd_Not_Invoiced`, `Amt_Rcd_Not_Invoiced`, 
  `Qty_to_Invoice`, `Quantity_Invoiced`. Stav objednávky je `Draft` 
  (otevřená) → `Partially Received` → `Received`; 
  `PurchaseOrderStatus` ty hodnoty drží na jednom místě. 
- Celý příjem je jedna transakce a řádky objednávky se čtou 
  s `UPDLOCK` (`FromSqlInterpolated`), aby dva souběžné příjmy 
  nepřijaly totéž množství dvakrát. Číslo příjmu se přiděluje až po 
  validaci, aby neúspěch nespálil číslo z řady. 
- Faktura se plní přes „Načíst řádky příjmů“ (`ReceiptLines`): řádek 
  dostane `Receipt_No`/`Receipt_Line_No` a `Purch_Order_No`/ 
  `Order_Line_No`. Řádek s `Receipt_No` **nezapisuje skladový 
  pohyb** – jen posune `Quantity_Invoiced` na příjmu i na 
  objednávce. Přímá faktura bez objednávky funguje dál a sklad si 
  zapisuje sama. 
- Jiná cena na faktuře než na příjmu: netknutá vrstva 
  (`Remaining_Quantity = Quantity`) se přecení na fakturovanou cenu, 
  jinak se účtování zastaví s hláškou – rozdíl u vyskladněného zboží 
  se řeší ručně. 
- Objednávka, na které je všechno přijaté i vyfakturované, se maže 
  v téže transakci jako faktura. Řádek, který už byl přijat, nelze 
  smazat a objednávku s příjmem nelze konvertovat na fakturu 
  „celou“ (zdvojila by sklad). 
- Příjem je nezměnitelný archiv (`PurchaseReceiptsController`, jen 
  Index + Card). **Storno příjmu zatím není implementované.** 
- No. Series: registr `PURCH_RECEIPT` → řada `PR-PRAHA-001`. 

## Setup: rozcestník a skrývání položek menu
- Setup je v levém menu jediná položka bez skupiny, která vede na 
  rozcestník `Setup/Index`: dlaždice seskupené po oblastech (Obecné, 
  Účetnictví, Prodej, Nákup, Sklad, Vozidla, Systém – pořadí drží 
  `SetupItem.Areas`) a nahoře filtr, který skládá diakritiku, takže 
  „rady“ najde „Číselné řady“. Oblast bez dlaždice se nezobrazuje. 
- Dlaždice jsou v tabulce `Setup_Item` (Code, Area, Title, 
  Description, Controller, Action, Sort_Order, 
  Required_Permission). Novou stránku nastavení přidáš řádkem, ne 
  úpravou view; zpátky na rozcestník vede z každé setup stránky 
  tlačítko „Back to Setup“. Dlaždici bez práva uživatel nevidí. 
- `Menu_Item.Hidden` znamená „stránka má svůj řádek, ale menu ji 
  nekreslí“ – tak ze Setup skupiny zmizely jednotlivé položky, 
  aniž by se cokoliv mazalo; chodí se na ně přes rozcestník. 

## Dokladová karta: akční lišta a automatické ukládání
- Tlačítka dokladu jsou nahoře v jedné liště (sdílený partial 
  `Views/Shared/_DocumentActions.cshtml`, model 
  `DocumentActionsViewModel`): vlevo název a číslo dokladu, vpravo 
  stav ukládání a akce. Pod formulářem už tlačítka nejsou. 
- Karta nemá Save. Formulář nese `data-autosave-url` a 
  `wwwroot/js/document-autosave.js` posílá každou změnu pole (change 
  i input, debounce 500 ms) na JSON endpoint 
  `SalesInvoiceHeaders/SaveHeader`. Stav se píše do lišty: 
  „Ukládám… / Uloženo / Chyba při ukládání“. 
- Validace je stejná jako u plného postu (`ValidateLookupFieldsAsync`), 
  odpověď jen vrací chyby po polích – JS je vypíše do 
  `asp-validation-for` spanu a pole označí `is-invalid`. Pole, která 
  počítá server (Amount, Amount Including VAT, normalizované kódy 
  číselníků), se z odpovědi obnoví; pole, ve kterém se zrovna píše, 
  se nepřepisuje. 
- Akce, která mění doklad (Účtovat, Convert to Order, Post), má 
  `data-requires-save`: nejdřív dokončí rozpracované uložení a když 
  selže, akci neprovede. Dotaz na potvrzení je v `data-confirm`, ne 
  v inline `onsubmit`. 
- Needitovatelný doklad (Status `Converted`) nedostane URL pro 
  autosave, takže se nespustí; `SaveHeader` ho navíc odmítne s 409. 
- Novou kartu na to napojíš trojicí: lištu postav do 
  `DocumentActionsViewModel`, formuláři dej `data-autosave-url` a do 
  sekce Scripts přidej `document-autosave.js`. Zatím je to jen na 
  prodejní kartě. 

## Rámec aplikace, role a domovská stránka
- Rám je v `Views/Shared/_Layout.cshtml`: horní lišta (globální 
  hledání → `Parts/Search`, pobočka z konstant `BranchDefaults`, 
  výchozí lokace a nabídka uživatele) a svislé menu vlevo. Na úzké obrazovce se menu 
  sbalí pod tlačítko (Bootstrap collapse). 
- Menu staví `NavMenuViewComponent` z tabulky `Menu_Item`: položka
  se kreslí, když má uživatel její `Required_Permission` (prázdné =
  vidí ji každý přihlášený), seskupené podle `Group_Name` a řazené
  podle `Sort_Order`. Aktivní položka se pozná podle controlleru,
  akce a `documentType`.
- Novou stránku do menu přidáš řádkem v `Menu_Item`
  (`Route_Values` nese dodatečná route data, `Icon` třídu
  Bootstrap Icons, `Required_Permission` kód práva). Ikony jsou
  lokální (`wwwroot/lib/bootstrap-icons`), ne z CDN. Tabulka
  `Role_Menu_Item` je pozůstatek původního mapování a nic ji už
  nečte.
- Role uživatele jsou v `User_Role`; `ICurrentRoleService` je vrací
  z přihlášeného účtu a používají se jen tam, kde opravdu jde
  o roli (widgety domovské stránky). Co kdo **smí** je právo, ne
  role – viz „Přihlášení, role a práva“.
- Domovská stránka: `Home/Index` poskládá feed z widgetů, které 
  má role v `Role_Home_Widget` (teď jen `PARTS_SALES`); role bez 
  widgetů dostane `Home/Welcome`. Jeden widget = jedna třída 
  `IHomeWidget` (`Code`, `Category`, `GetItemsAsync(date)`) 
  registrovaná v Program.cs pod kódem z `Home_Widget`. 
- Položky s `IsOverdue` jdou do červeného pruhu „Po termínu“, ten 
  je nezávislý na vybraném dnu; ostatní do sekce „Na vybraný den“. 
  Stavové položky (K vydání, Čeká na zboží) se ukazují jen pro 
  dnešek, datumové (`Expected_Receipt_Date`, 
  `Promised_Delivery_Date`, datum příjmu) pro vybraný den. 
- Přepínání dnů i záložek načítá `Home/Feed?date=&category=` 
  (partial `_Feed`) přes fetch, bez reloadu stránky. Dotazy 
  agregují v SQL; prodejní widgety sdílí `SalesOpenLineProvider`, 
  aby se krytí skladem počítalo jednou za request. 
- Podpůrné stránky: `Parts/Search` („Hledat díl“ – zásoba po 
  lokacích, množství na objednávkách, nejbližší termín, a navíc 
  doklady podle čísla) a `GoodsReceipt/Index` („Příjem zboží“ – 
  otevřené nákupní objednávky k příjmu). 

## Přihlášení, role a práva
- Přihlášení staví na ASP.NET Core Identity, ale **jen** pro účty
  a hesla: `ApplicationUser : IdentityUser` (navíc `Full_Name`,
  `Branch_ID`, `Salesperson_Code`, `Is_Active`,
  `Must_Change_Password`), kontext je `IdentityUserContext`, žádné
  Identity role. Tabulky `AspNetUsers` a spol. zakládá ručně
  migrace 016, stejně jako všechno ostatní v tomhle projektu.
- Celá aplikace je chráněná fallback policy (přihlášený uživatel);
  výjimku má jen přihlašovací stránka a statické soubory
  (`MapStaticAssets().AllowAnonymous()`, jinak by se login načetl
  bez stylů).
- První administrátor vzniká při startu z konfigurace
  `Seed:AdminLogin` / `Seed:AdminPassword` (user secrets, do
  repozitáře hesla nepatří) a jen když v DB není žádný uživatel.
  Nastavíš je `dotnet user-secrets set "Seed:AdminPassword" "..."`.
- Lokace uživatele jsou v `User_Location`; aktivní uživatel musí
  mít aspoň jednu a právě jednu výchozí, hlídá to karta uživatele
  při ukládání. Má-li uživatel pobočku, smí mít jen lokace té
  pobočky (`Location.BranchID`).
- Heslo se resetuje vygenerováním dočasného (ukáže se jednou)
  a nastavením `Must_Change_Password`; dokud si ho uživatel
  nezmění, pustí ho `MustChangePasswordMiddleware` jen na
  `Account/ChangePassword`. Pět chybných pokusů účet na 15 minut
  uzamkne (Identity lockout), zámek sundá tlačítko **Odemknout** na
  kartě uživatele – to je něco jiného než **Zablokovat**, které
  vypíná `Is_Active`.
- Práva: katalog je `Permission` (kód `Oblast.Doklad.Akce`, např.
  `Sales.Order.Post`), rolím je dává `Role_Permission`, výjimky
  jednotlivci `User_Permission`. **Efektivní právo** = sjednocení
  práv rolí + výjimky s `Is_Granted = 1` − výjimky s
  `Is_Granted = 0`; zákaz vyhrává. Počítá to `PermissionService`,
  výsledek drží v cache na uživatele a `Invalidate` /
  `InvalidateAll` ji zahodí při změně práv.
- Vynucení: `[HasPermission("Sales.Order.Post")]` na controlleru
  nebo akci (policy se vyrábí za běhu, katalog práv tedy může růst
  v DB). Dokladové controllery obsluhují čtyři typy dokladů jednou
  akcí, pro ně je `[HasDocumentPermission("Sales", "Post")]`, které
  si typ přečte z requestu. Zamítnutí = `Account/Denied` se stavem
  403. Účtování, mazání a příjem mají vždy vlastní právo.
- V UI se tlačítko bez práva nekreslí: `DocumentActionViewModel` má
  `RequiredPermission` (tak mizí i **Účtovat**), ostatní karty
  a seznamy se ptají přes `@inject ICurrentUserService CurrentUser`.
  Schování je jen slušnost, rozhoduje vždycky server.
- Setup → **Role a práva** je matice práv × rolí, Setup →
  **Uživatelé** karta uživatele (role, lokace, výjimky, reset
  hesla, blokace) a Setup → **Log změn** prohlížeč `Audit_Log`,
  kam se zapisují přihlášení (i neúspěšná) a změny uživatelů, rolí
  a práv (`AuditLogService`).
- Přihlášení externím účtem není hotové, ale má své místo:
  `ExternalSignInExtensions.AddCardisExternalSignIn` v Program.cs
  a tabulka `AspNetUserLogins`.

## Práce s DB
- Ruční SQL skripty jsou v `Database/Migrations/NNN_*.sql`, pouštěj 
  je `sqlcmd ... -f 65001` (jsou v UTF-8 a obsahují diakritiku), každý 
  začíná `USE [CARDIS_test]; GO` (pro jinou databázi se ta řádka 
  přepíše), je idempotentní a jen zakládá/rozšiřuje – nic nemaže.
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