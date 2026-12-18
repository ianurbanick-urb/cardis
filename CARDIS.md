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
Pole, za kterým je číselník, se dnes píše jako `<lookup asp-for="..."
entity="..." />` – jeden tag helper nad `LookupService`, viz **Sdílený
lookup** níž. Popis v tomhle odstavci je starší `<datalist>` pattern,
ze kterého lookup vyrostl; drží se ho už jen pár polí mimo `<lookup>`.
Pole se nikdy nedělá jako `<select>`, ale jako textový input
s našeptáváním z nativního `<datalist>`:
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

## Sdílený lookup: sloupce, hledání, zakládání
`Services/LookupService.cs` je registr všech číselníků a jediný dotaz za
nimi; `wwwroot/js/lookup.js` je jediné chování nad nimi – našeptávač,
vyhledávací okno (jedno na stránku, v `_Layout`) a kontrola při odchodu
z pole. Nic z toho neví, který číselník zrovna obsluhuje: definice
v `LookupService` říká sloupce, dotaz, kolik se musí napsat a jestli jde
záznam založit.

- **Sloupce** jsou `LookupColumn(Field, Title)` nad `LookupRow`, která
  má `Extra`, `Extra2` a `Number`. Zákazník i dodavatel ukazují
  **Město** (`Extra`, z `Address`) a **IČO** (`Extra2`,
  `RegistrationNo` – to je pole, které plní i načtení z ARES).
- **Hledá se podle čísla, názvu, města a IČO.** Číslo a IČO plným
  prefixem bez `COLLATE`: žádné z nich nenese diakritiku a prefix je
  jediný tvar tohohle hledání, na který se dá nasadit index. Název
  a město, kde diakritika žije, se porovnávají pod
  `Collations.Loose` = **`Slovak_CI_AI`**, tedy `_AI` variantou
  kolace databáze – `CARDIS_test` je `Slovak_CI_AS`, takže velikost
  písmen už neřeší, ale „Novak“ by „Nováka“ nenašel. `COLLATE` jde
  na sloupec, ne na parametr, a jen na ty dva: oba jsou stejně
  `Contains`, který skenuje tak jako tak. Výsledné SQL:
  `[c].[Name] COLLATE Slovak_CI_AI LIKE @p ESCAPE N'\'` – escapování
  zástupných znaků přidává EF samo.
- **Blokovaný záznam se nenabízí** (`Blocked != 1`), i když se trefíte
  jeho IČO. Pořadí zůstává „co jste napsali přesně, pak co tím
  začíná, pak zbytek“.

### Tlačítko „Nový" v okně a návrat na doklad
Číselník, jehož záznamy se dělají rukou, nese v definici `CreateUrl`,
`CreateLabel` a `CreatePermission` (zákazník → `/Customers/New`,
`Customers.Edit`; dodavatel → `/Vendors/New`, `Vendors.Edit`). Je to
něco jiného než `CreateFromAction`, který založí položku z katalogu
výrobce bez ptaní – tohle je formulář, který uživatel vyplní, a tedy
odchod ze stránky a návrat.

- **Jestli to smí, rozhoduje server.** `/Lookup/Search` vrací
  `allowCreate` podle `CreatePermission` přihlášeného uživatele;
  bez práva se patička okna vůbec nekreslí a karta sama vrátí 403.
  Skrytí tlačítka je slušnost.
- **Popisek nese, co uživatel napsal**, jakmile hledání nic nenašlo:
  „Nový zákazník: Pneuservis Kolínská“. V tu chvíli je založení jediné,
  co zbývá, a ten text je to, z čeho vznikne. Do karty jde jako `name`,
  nebo jako `registrationNo`, jsou-li to samé číslice.
- **Před odchodem se doklad uloží** (`cardisDocumentAutosave.flush()`).
  Hlavička, která se uložit nedá, uživatele nechá na místě s hláškou
  v patičce okna – vrátit se k prázdné hlavičce by bylo horší než
  nejít nikam.
- **`returnUrl` a `returnField`** jedou s odkazem a karta je vrací
  skrytým polem zpátky. Po uložení redirect na `returnUrl` doplněný
  o `lookupField` a `lookupValue`; `lookup.js` je při načtení stránky
  vyzvedne, **vymaže z adresy** (`history.replaceState` – je to pokyn
  k jednomu provedení, reload nesmí vybrat zákazníka podruhé) a dosadí
  hodnotu přes `Field.accept`, takže vyletí `lookup:selected` a na něm
  visí všechno ostatní: výchozí hodnoty z partnera, dopočet splatnosti
  a uložení autosavem. Tlačítko „Zpět na doklad“ se vrací bez uložení.
- **`returnUrl` se ověřuje** (`Controllers/LookupReturn.cs`,
  `Url.IsLocalUrl`): jen lokální relativní adresa, jinak by každá karta
  byla přesměrovávač na cizí web a uživatel by měl plné právo myslet si,
  že je pořád tady. Ověřuje se **na vstupu i při postu**, a `ModelState`
  se pro ta dvě pole zahazuje (`ForgetReturnInput`) – tag helper jinak
  vykreslí hodnotu z requestu místo té, kterou controller schválil, a
  karta by s sebou nosila adresu, kterou už jednou odmítla.

### Číslo se přiděluje až při uložení
`Customers/New` i `Vendors/New` jen **vykreslí prázdný formulář**:
nezapisují nic a netahají číslo z řady. Záznam vzniká prvním uložením
(`Card` POST, `IsNew`), a teprve tam si řekne o číslo. Dřív `New`
založilo „New Customer“ a hned přesměrovalo na kartu, takže každé
otevření a rozmyšlení si – což je přesně to, co se děje při zakládání
z lookupu – nechalo v číselné řadě díru a v tabulce prázdný záznam.
U dodavatele platí, že **ručně napsané číslo má přednost**; to je cesta
pro pobočku, která řadu nastavenou nemá, a karta to řekne, když řada
pomoct nedokáže.

Obě čísla (`CustomerNo`, `Vendor.No_`) jsou ve view modelech
**nullable**. Pod `<Nullable>enable</Nullable>` je `string` bez otazníku
implicitní `[Required]`, což prázdnou novou kartu odmítlo – a protože
`Customer No.` je readonly a nemá u sebe `asp-validation-for`, hláška
neměla kde vyjít a karta se jen tiše vrátila. Proto mají obě karty
`asp-validation-summary="ModelOnly"`.

## Načtení z ARES (karta zákazníka a dodavatele)
Tlačítko **Load from ARES** u pole IČO vyplní kartu z registru
ekonomických subjektů. Server: `Services/AresService.cs` +
`Controllers/AresController.cs`, adresa je **REST API v3**,
`https://ares.gov.cz/ekonomicke-subjekty-v-be/rest/ekonomicke-subjekty/{ico}`.
Klient: `wwwroot/js/ares-lookup.js`, jeden soubor pro obě karty.

- **IČO se normalizuje** (`AresService.NormalizeIco`): jen číslice,
  doplnění nul zleva na osm. IČO má osm míst a lidé ho píšou s mezerami,
  s „CZ“ vepředu nebo bez nul, které krátké IČO má – „6947“ je 00006947
  a registr odpovídá jen dlouhému tvaru. Devět číslic se odmítne: to už
  není krátké IČO, to je jiné číslo.
- **Šest konců, ne jeden** (`AresOutcome`): `Found`, `NotFound`,
  `InvalidIco`, `Timeout`, `Unavailable`, `BadResponse`. Služba kvůli
  nim nevyhazuje výjimky – každý je pro uživatele něco jiného a výjimka
  je slepí do jednoho. Controller je mapuje na stav a hlášku, skutečnou
  příčinu (včetně `kod`/`popis` z ARES) posílá do `ILogger`, a kolem
  všeho má `catch (Exception)`, který vrací JSON. **Nic z téhle akce
  nesmí skončit na chybové stránce**: karta čte odpověď jako JSON,
  takže HTML je pro ni chyba parsování a uživateli se ohlásí jako
  „nepodařilo se načíst“ o registru, který za nic nemohl.
- **HttpClient má `Timeout` 10 s** a hlavičku `User-Agent: CARDIS/1.0`
  (`Program.cs`). Výchozích 100 s je víc, než kolik uživatel u tlačítka
  vydrží; ARES odpovídá do půl sekundy.

### Zápis do polí karty
Pole karty mají tři tvary a `wwwroot/js/ares-lookup.js` je musí rozlišit:
lookup s našeptávačem (`<input>` v `[data-lookup-entity]`), lookup
v režimu `Select` (který tag helper vyrenderuje jako `<select>`
v `.lookup`, takže `closest('[data-lookup-entity]')` sedí i na něm)
a obyčejný `<input>`. **Tohle byla ta chyba**, kvůli které tlačítko
hlásilo „Data se nepodařilo načíst.“: starší kód měl `selectByValue`,
který sahal na `el.options`, a `CountryCode` se mezitím stal lookupem,
tedy `<input>` – `el.options` není iterovatelné, zápis spadl na
`TypeError`, nad ním byl `catch`, který to vydával za selhání načtení,
a uživatel koukal na šest správně vyplněných polí a hlášku, že nic
nedorazilo. Každá karta navíc nesla vlastní kopii té obsluhy a kopie
se už rozešly (dodavatelská zapomínala obchodní skupinu).

- **Hodnota do lookupu jde přes `Field.fill` + `await field.validate()`**,
  ne přiřazením `.value`. `validate()` ji dohledá (a vrátí `false` pro
  kód, který číselník nezná), takže čekat se na něj musí dvakrát proto:
  kvůli odpovědi a kvůli tomu, že další pole se smí psát až potom.
- **Pořadí polí v `MAPPING` je významné.** PSČ se píše **před** městem,
  protože vyplnění PSČ přepíše město podle číselníku – karta to tak dělá
  schválně – a sídlo subjektu zná registr, kdežto číselník zná
  k jednomu PSČ jednu reprezentativní obec (30100 → „Bolevec (část)“,
  zatímco ARES u téhož subjektu říká „Plzeň“).
- **Přepíše se jen prázdné pole.** „Už vyplněné“ se měří proti stavu
  **před** během, ne proti živé hodnotě: jinak by město, které o krok
  dřív dopsalo PSČ, vypadalo jako hodnota uživatele. Co se podle
  hlášení ponechalo, se na konci běhu vrátí zpátky – „ponecháno beze
  změny“ musí platit, když běh skončí, ne jen když se to rozhodlo.
  Vyplněná pole přepíše až tlačítko **Přepsat i vyplněná pole**.
- Výsledek se hlásí do `#aresLookupNote` (co se doplnilo, co se
  ponechalo, která hodnota není v číselníku CARDIS), chyby do
  `#aresLookupError`. Chyba zápisu do karty se hlásí jako chyba zápisu,
  ne jako chyba načtení – je to vada CARDIS a poslat uživatele hledat ji
  do registru je ztráta času.
- `pravniForma` z registru se nikam nemapuje: CARDIS pro právní formu
  nemá pole a ARES vrací jen číselný kód („112“), ne název.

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
- **Množství k příjmu se předvyplňuje při každém otevření stránky**
  ze zbývajícího množství řádku (`Quantity − Quantity_Received`),
  nikdy z předchozího odeslání. Odmítnutý příjem vrací zadané
  hodnoty přes `TempData`, aby uživatel nepřišel o rozepsaný
  částečný příjem – bez toho se stránka naplnila znovu z objednávky
  a tiše nahradila zadané 3 celými 6, takže druhé kliknutí přijalo
  víc, než kdo chtěl. Sada samých nul se nepřenáší: po chybě nesmí
  zůstat prázdno jen kvůli té chybě.
- **Řádek, který přijmout nejde, se neskrývá** – zůstane vidět
  a vedle sebe má větu, proč se nepřijímá. Když to nejde kvůli
  zboží (není `Inventory`, není v číselníku, řádek nemá zboží),
  předvyplní se **nula**, aby zbytek objednávky prošel bez ručního
  nulování; nula přebije i hodnotu vrácenou po odmítnutém příjmu,
  protože na takovém řádku by každé jiné číslo příjem odmítl znovu.
  Řádek bez objednaného množství nebo už celý přijatý je na nule
  sám od sebe. Hláška o nezadaném množství rozlišuje „nic jste
  nezadali“ od „objednávka je celá přijatá“ a vypíše plně přijaté
  řádky.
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
- Jiná cena na faktuře než na příjmu: viz *Cenový rozdíl* níže. 
- Objednávka, na které je všechno přijaté i vyfakturované, se maže 
  v téže transakci jako faktura. Řádek, který už byl přijat, nelze 
  smazat a objednávku s příjmem nelze konvertovat na fakturu 
  „celou“ (zdvojila by sklad). 
- Příjem je nezměnitelný archiv (`PurchaseReceiptsController`, jen 
  Index + Card). **Storno příjmu zatím není implementované.** 
- No. Series: registr `PURCH_RECEIPT` → řada `PR-PRAHA-001`. 

### Dostupnost příjmu k fakturaci
`IPurchaseReceiptInvoicingService` (`Services/PurchaseReceiptInvoicing.cs`) 
je jediné místo, které počítá, co z příjmu ještě jde fakturovat: 
**přijato − `Quantity_Invoiced` − množství na řádcích jiných 
rozpracovaných faktur**, které na ten řádek příjmu ukazují. Bez 
třetího členu by si dvě rozpracované faktury mohly vzít tentýž příjem 
celý a selhala by až ta druhá – při účtování, před někým, kdo neměl 
jak to vědět. Výběr příjmů i zakládání faktury z objednávky berou 
číslo odtud, účtování si ho pod zámkem ověří znovu. 
Cena řádku: **cena z řádku objednávky → cena z řádku příjmu → 
`Item.Unit_Cost`**; na faktuře zůstává upravitelná. 

### Dvě cesty k faktuře 
- **„Vytvořit fakturu“ na objednávce** (`InvoiceFromReceipts`): z 
  příjmů té objednávky, které mají co fakturovat, založí 
  **rozpracovanou** fakturu (hlavička z objednávky + doplnění z 
  dodavatele, typ objednávky, lokace) a otevře ji. Neúčtuje – číslo 
  faktury dodavatele a jeho cenu doplňuje člověk. Nic přijatého → 
  hláška. `ConvertToInvoice` zůstává pro objednávku **bez** příjmu. 
- **„Načíst řádky příjmů“ na faktuře** (`ReceiptLines`): filtry 
  dodavatel, objednávka, příjemka, zboží a datum; sloupec *Na jiných* 
  ukazuje, co si z téhož příjmu vzala jiná rozpracovaná faktura. 
  Faktura **bez dodavatele** nabídne příjmy všech dodavatelů a ten, 
  jehož příjem se načte, se doplní i s výchozími hodnotami 
  (`AdoptVendorFromReceiptAsync`); faktura, která už dodavatele má, 
  cizí příjmy nenabídne ani nepřijme. 
- Obě akce i obě tlačítka hlídá `Purchase.Invoice.Edit`. 

### Cenový rozdíl 
Dodavatel vyfakturuje jinou cenu, než za kterou se zboží přijalo. 
Kam rozdíl jde, rozhoduje stav skladové vrstvy: 
- **Netknutá vrstva a faktura na celé její množství** – netknutá 
  znamená, že z ní nic neodešlo (`Remaining_Quantity = Quantity` a 
  neukazuje na ni žádná `Item_Application_Entry`; rezervace zboží jen 
  slibuje, nehýbe s ním, takže rezervovaná vrstva je pořád netknutá). 
  Vrstva se přecení a celá fakturovaná částka jde na účet zásob: 
  nová cena je prostě ta správná. 
- **Všechno ostatní** (z vrstvy už něco odešlo, nebo faktura pokrývá 
  jen část jejího množství) – vrstva zůstane, jak je. Na účet zásob 
  jde `fakturované množství × cena vrstvy`, tedy hodnota odpovídající 
  ILE, a rozdíl jde na `Adjusted_Cost_Account` z matice 
  (`General_Group_Code` × `Product_Group_Code` řádku): debet při 
  kladném rozdílu, kredit při záporném. Popis zápisu uvádí 
  „Cenový rozdíl“ a číslo příjemky. DPH a závazek se počítají z 
  fakturované částky, takže G/L sedí. 

Proč ne přecenit vždycky: co odešlo, je už v cizím COGS a zpětně to 
přepsat nejde; a přecenit celou vrstvu kvůli faktuře na její část by 
rozdíl rozpustilo i do množství, které nikdo nefakturoval. 

`Adjusted_Cost_Account` prázdný v dotčené kombinaci účtování zastaví 
hláškou „Chybí účet adjustovaných nákladů v matici pro X × Y.“ – 
nová kombinace v Setupu si ho doplní z účtu zásob, vymazat ho jde jen 
úmyslně. Částka rozdílu se ukládá na zaúčtovaný řádek do 
`Cost_Adjustment_Amount`. 
Faktury bez odkazu na příjemku (přímé) se tohohle netýkají. 

**Matice sama dostala stránku až se skriptem 028** (Setup →
Účetnictví → Matice nastavení účtování, právo `Setup.General.View` /
`.Edit`): `General_Posting_Setup` se do té doby jen seedovala
skriptem a četla, přestože kam rozdíl spadne je účetní rozhodnutí.
Stránka ukazuje všech sedm účtů kombinace, každý účet ověří proti
`Chart_of_Accounts` a prázdný účet adjustovaných nákladů zvýrazní.
Víc se o účtu v CARDIS ověřit nedá – `Account_Class` je jen třída,
příznak „účtovatelný“ neexistuje. Práva `Setup.Accounting.*` ze
skriptu 016 zůstávají nepoužitá; stránka jede na `Setup.General.*`
jako sousední položky Setupu.

### Účtování faktury 
- `PostAsync` je obal nad `PostOnceAsync` přes 
  `ReservationPosting.RetryOnDeadlockAsync` (max 3×): dvě faktury k 
  témuž příjmu berou stejné zámky ve stejném pořadí, takže deadlock 
  je srážka, ne vada, a uživatel v jejím řešení nemá roli. 
- **Číslo faktury dodavatele je povinné.** Bez něj nejde závazek 
  spárovat s tím, co dodavatel poslal, a druhá kopie téže faktury 
  nemá podle čeho být poznána. 

## Rezervace zboží (tabulka, služba, diagnostika)
Rezervace není množství na lokaci, ale **závazek vůči konkrétnímu
zdroji**: tenhle kus z téhle vrstvy `Item_Ledger_Entry`, nebo tenhle
kus z tohohle řádku nákupní objednávky, patří tomuhle řádku prodejní
objednávky. Proto je vidět, čí zboží to je, až přijde na sklad.
- **`Reservation_Entry`** (skript 025) je jediný zdroj pravdy. Jeden
  řádek = jeden závazek mezi poptávkou (`Source_Type` /
  `Source_Document_No` / `Source_Line_No`, zatím jen `SalesLine`) a
  zdrojem (`Reservation_Type`: `Stock` → `Supply_Entry_No`,
  `PurchaseLine` → `Supply_Document_No` + `Supply_Line_No`;
  `Worksheet` → řádek sešitu požadavků, taky přes
  `Supply_Document_No` + `Supply_Line_No`). `Quantity` je vždy
  kladné. `Parent_Entry_No` ukazuje
  na záznam, ze kterého tenhle vznikl převodem nebo dělením.
- **Záznamy se nikdy nemažou.** `Status` jde `Open` → `Closed`
  (splněno nebo převedeno) nebo `Canceled` (zrušil uživatel) a
  `Status_Changed_By` / `Status_Changed_Date` říkají kdo a kdy; u
  nově založeného záznamu jsou shodné s `Created_*`.
- **`Reserved_Quantity` je cache, ne účetnictví.** Je na vrstvě
  (`Item_Ledger_Entry`), na řádku prodejní objednávky
  (`Sales_Invoice_Line`) i na řádku nákupní objednávky
  (`Purchase_Line`), všude `decimal(18,2) NOT NULL DEFAULT 0`, a
  **vždy se přepočítává ze součtu otevřených záznamů** v téže
  transakci – nikdy se nepřičítá ani neodečítá. Spadlá transakce tak
  nemůže nechat číslo, které tiše lže.
- **`IReservationService` / `ReservationService`** umí
  `GetAvailabilityAsync` (na skladě / rezervováno / dostupné, zvlášť
  pro sklad a pro zboží na cestě), `ReserveAsync` (`Auto` =
  nejdřív sklad, pak nákup, zbytek do sešitu požadavků;
  `StockOnly`, `PurchaseOnly`, `WorksheetOnly`,
  `WorksheetUrgentOnly`),
  `CancelAsync`, `CheckLineChangeAsync` / `CheckDocumentChangeAsync`,
  `RecalculateReservedQuantitiesAsync` a `CheckConsistencyAsync`.
  Rezervovat lze jen řádek prodejní **objednávky** typu `Item`
  s lokací a nejvýš do nevydaného množství řádku.
- Ze skladu se bere **FIFO** (`Posting_Date`, pak `Entry_No`),
  z nákupu podle **očekávaného data příjmu**, pak čísla objednávky a
  řádku; řádek bez data jde naschvál na konec. Jeden záznam na
  vrstvu / na nákupní řádek. Co nepokryje sklad ani nákup, jde do
  **sešitu požadavků** – a tam už nic neomezuje množství
  dostupností, protože řádek sešitu *je* ta věta „tohle dostupné
  není“.
- **Souběh:** všechno běží v jedné transakci a všechny zámky jdou
  přes `ReservationPosting`, které je **jediná odpověď na otázku
  „v jakém pořadí“**: nejdřív vrstvy `Item_Ledger_Entry`, pak řádky
  nákupních objednávek, nakonec řádky prodejních. Příkazy
  (`LockOpenLayersAsync`, `LockOutstandingPurchaseLinesAsync`,
  `LockSalesLinesAsync`) jsou pro rezervaci, výdej i příjem tytéž,
  s `UPDLOCK, ROWLOCK`. Cesta, která potřebuje hodnotu dřív, než umí
  pojmenovat co zamknout, si ji přečte **bez zámku** a pod zámkem ji
  ověří znovu. Po zamčení se volné množství spočítá **znovu ze
  záznamů**, ne z cache. Přepočet po akci se dělá jen na řádky,
  kterých se daná transakce dotkla – přepočet „po položce“ by sahal
  na řádky, které drží jiná transakce, což je deadlock, ne pojistka.
  Oběť deadlocku (SQL 1205) se celá zopakuje, nejvýš třikrát
  (`RetryOnDeadlockAsync`, obaluje i účtování výdeje a příjmu).
- **Změna řádku s rezervací:** `CheckLineChangeAsync` vrací buď
  `null` (smí se), nebo hlášku `Řádek má rezervaci, nejdřív ji
  zrušte.` Snížení množství, které rezervaci pořád pokryje, je
  povolené. Napojeno na `SalesInvoiceHeaders.DeleteLine`.
- **`Reserved_Quantity` na prodejním řádku je součet *všech*
  otevřených záznamů**, i typu `Worksheet`. Výdej ale spotřebovává
  jen záznamy typu `Stock`, takže slib „objednáme to“ nikomu
  nebrání vydat to, co na skladě opravdu je.
- **Oprávnění:** `Sales.Order.Reserve`,
  `Sales.Order.CancelReservation`, `Inventory.Reservation.View`
  (v rolích ADMIN, PARTS_SALES a WAREHOUSE; MANAGER dostal `.View`
  svým blanket pravidlem).
- **Stránka `Reservations/Index`** (dlaždice Setup → Sklad) už není
  náhražka UI – od chvíle, kdy rezervace umí karta objednávky, drží
  to, co jedna karta ukázat nemůže: záznamy napříč doklady s filtry,
  detail, výpočet dostupnosti, kontrolu konzistence, přepočet a
  testovací rezervování/rušení na libovolném řádku.

## Rezervace na kartě prodejní objednávky
Rezervovat se dá **jen na prodejní objednávce** a **jen na řádku typu
Item s lokací a zbožím**. Nabídka ani nabídka/faktura/dobropis
rezervace nemají: nabídka není odsouhlasená a faktura je vyrovnání
slibu, ne slib sám (`ReservationsApply` na view modelu).
- **Dva sloupce.** *Rezervováno* je cache na řádku (součet všech
  otevřených záznamů) a je zároveň odkazem do okna Rezervace řádku.
  *Krytí* je štítek, který říká, **čím** je to kryté – samotné číslo
  nerozliší kus na regále od kusu na objednávce, kterou ještě nikdo
  neposlal.
- **Štítky** počítá `IReservationCoverageService` na serveru, karta
  je jen vykreslí: `Kryto ze skladu` (celé nevydané množství ze
  skladu), `Čeká na dodávku <PO> +N` (jen nákup; první objednávka
  jménem, zbytek počtem, aby se štítek vešel), `V sešitu`,
  `Bez krytí` a `Částečně`. **Částečně** je buď smíšené krytí, nebo
  krytí, které nedosáhne na celé nevydané množství – řádek z půlky
  na regále a z půlky na objednávce není ani jedno z toho, a tvrdit
  jedno by tu druhou půlku zamlčelo. Rozpis je v tooltipu vždy.
  Řádek, který rezervovat nejde, **nemá štítek žádný** – „Bez krytí“
  u komentáře by bylo sebevědomé tvrzení o něčem, co se netýká.
- **Rozsah akce**: zaškrtnuté řádky, jinak všechny. Zaškrtávátka
  žijí jen v prohlížeči a jedou s akcí; tlačítko říká dopředu
  „Rezervovat (3 označené)“ nebo „Rezervovat (všechny)“ a potvrzení
  jmenuje počet řádků, které se opravdu zkusí – **stejné číslo pak
  hlásí i souhrn**, jinak by si odporovaly.
- **Pět voleb** (Automaticky, Jen sklad, Jen sešit, Jen sešit –
  rychlý, Zrušit rezervaci) jede jednou akcí `Reserve`; `Cancel` není
  mód služby, ale v menu je položkou jako ostatní, tak cestuje jako
  mód. *Jen sešit* a *Jen sešit – rychlý* se liší jen tím, do kterého
  sešitu lokace řádek spadne (`ReservationMode.WorksheetKindOf`) –
  sklad ani otevřené objednávky **neobchází ani jedna**
  (`IsWorksheetOnly`). Rychlá fronta účtuje na `URGENT`, protože to
  říká **mód**, ne jak kdo ten sešit zrovna nastavil: `URGENT` se
  předá `FindOrCreateLineAsync` jako přepis, kdežto běžná fronta
  nepředá nic a dál si bere `Default_Order_Type` sešitu. Právo se
  kontroluje **per volba** (`Sales.Order.Reserve` /
  `Sales.Order.CancelReservation`) – skrytí položky v menu je
  slušnost, rozhoduje server. `PurchaseOnly` karta nenabízí a
  posláním pole si ho nikdo nevynutí.
- **Množství se nepočítá tady.** `ReserveAsync` si nevydané mínus
  rezervované odvodí samo; dopočítat to v controlleru by byl druhý
  názor na tutéž otázku.
- **Chyba jednoho řádku ostatní nezastaví** – doklad s osmi řádky a
  jedním neznámým zbožím má skončit se sedmi rezervacemi a jednou
  chybou, ne bez ničeho. Souhrn proto odděluje **chyby** (něco se
  pokazilo) od **přeskočených** (doklad je takový, jaký je: jiný typ
  řádku, chybí lokace, vše vydáno, vše rezervováno).
- **Dvojklik**: formulář má příznak `submitting`. Tlačítka se
  zneviditelňují **až o tik později** – zakázané tlačítko se do
  odeslání nezapočítá, takže vypnout je rovnou v obsluze `submit` by
  shodilo `mode` ze samotného odeslání (vyladěno proti živé kartě).
  Server je navíc sám o sobě odolný: druhý pokus najde řádek už
  rezervovaný a přeskočí ho.
- **Formulář má `data-requires-save="false"`.** `document-autosave.js`
  jinak každý POST v `<main>` zachytí, uloží hlavičku a pošle znovu
  přes `form.submit()` – a to nenese stisknuté tlačítko, takže by se
  volba ztratila. Rezervace čte řádky, ne neuloženou hlavičku, takže
  tu není co flushovat.
- **Okno Rezervace řádku** (`LineReservations`) ukazuje **i uzavřené
  a zrušené** záznamy a u každého řetěz přes `Parent_Entry_No` –
  záznamy se nemažou, takže tohle je místo, kde se odpoví „kdo to
  slíbil a jak to dopadlo“. Zrušit jde celý řádek i jednotlivý
  záznam. Čtení okna nepotřebuje víc práv než čtení objednávky.
- **Řetěz staví `IReservationChainService`** – vytažený z
  `ReservationsController`, protože ho teď kreslí dvě stránky a
  druhá kopie té procházky by byla druhá šance splést si pojistku
  proti smyčce v `Parent_Entry_No` (není to cizí klíč).
- **Odmítnutí smazání řádku** (`CheckLineChangeAsync`) se na kartě
  ukáže i s **odkazem do okna** té konkrétní řádky. Samotná věta
  „nejdřív ji zrušte“ nechá uživatele stát – na kartě nic neříká,
  kde se rezervace ruší.

## Rezervace a účtování skladových pohybů
Sklad opouští zboží v CARDIS **jedinou cestou** –
`InventoryFifoConsumer.ConsumeAsync`. Volá ji výdej z prodejní
objednávky, přímá prodejní faktura, servisní faktura i dobropis
nákupu (vratka dodavateli); jiné místo záporný skladový pohyb
nevytváří. Proto stačí jedno místo, které ví o rezervacích:
- Parametr `reservedFor` říká, **čí** ten výdej je. Řádek s ním
  nejdřív spotřebuje **své vlastní otevřené rezervace typu `Stock`,
  a to z těch vrstev, které jmenují** (`Supply_Entry_No`), v pořadí
  stáří vrstev. Není to prosté FIFO: nejstarší vrstva může patřit
  někomu jinému a vzít ji by tiše porušilo jeho závazek.
- Zbytek nad rezervované se bere **jen z volného množství**
  (`Remaining_Quantity` − rezervováno na vrstvě), FIFO. Když volné
  nestačí, **nezaúčtuje se vůbec nic** a vrátí se hláška
  `Zboží je rezervováno pro jiný doklad, volně dostupné množství je
  X.` Pokud na položce není rezervováno nic, zůstává původní hláška
  `Nedostatek skladu…` – chování mimo rezervace se nemění.
- Cesty bez `reservedFor` (servis, dobropis nákupu, přímá faktura
  bez objednávky) **smí sáhnout jen na volné množství**. Faktura
  udělaná z objednávky `reservedFor` dostane, protože rezervace
  patří tomu řádku objednávky.
- **Spotřebovaná rezervace** se zavře celá (`Closed`, uživatel a čas
  účtování), nebo se **rozdělí**: spotřebovaná část vznikne jako
  nový `Closed` záznam s `Parent_Entry_No` na původní a původní
  zůstane `Open` se sníženým `Quantity` (`CloseOrSplit`). Žádný
  řádek se nepřepisuje do neexistence.
- **Rezervace typu `PurchaseLine` výdej nemění.** Řádek proto nelze
  vydat nad to, co má ze skladu (vlastní rezervované + volné) – že
  mu něco slíbila nákupní objednávka, mu cizí zboží nedává.

**Příjem převádí závazek** (`TransferReservationsAsync`): po vzniku
vrstvy z řádku nákupní objednávky se otevřené rezervace typu
`PurchaseLine` na tom řádku (nejstarší první) převedou do výše
přijatého množství. Plně převedená se zavře, částečně převedená se
rozdělí stejně jako výše, a pro převedené množství vznikne **nový
otevřený záznam typu `Stock`** se stejnou poptávkou,
`Supply_Entry_No` = nová vrstva a `Parent_Entry_No` = uzavřený
`PurchaseLine` záznam, ze kterého vznikl. Řetěz se tím dá číst až
k objednávce, na které se zboží koupilo. Příjem bez rezervací se
nemění.

**Změna nákupního řádku:** `CheckPurchaseLineChangeAsync` odmítne
snížení pod rezervované množství i smazání řádku hláškou, která
**jmenuje prodejní objednávku a řádek** (`Řádek je rezervován pro
SO… řádek N, nejdřív zrušte rezervaci.`) – uživatel musí jít za tím,
kdo čeká. Napojeno na `PurchaseHeaders.DeleteLine` a na
`ConvertToInvoice` (konverze objednávku vyřadí bez příjmu, takže by
slíbené zboží nikdy nedorazilo).

**Kontrola po zaúčtování:** `AuditAfterPostingAsync` proběhne po
každém úspěšném commitu účtování nad položkami, kterých se doklad
týkal, a nesrovnalost zapíše přes `ILogger` jako error; ve vývojovém
režimu zaloguje i to, že je vše v pořádku. Běžící kontrola nesmí
dobře zaúčtovaný doklad shodit – výjimka se jen zaloguje.

## Sešit požadavků (fronta „co objednat“)
Sešit **není nákupní objednávka** a nebydlí v nákupních tabulkách.
Je to fronta toho, co se má koupit – a každý řádek nese dvě různé
věci dohromady: co už je někomu slíbené a co si nákupčí přidal sám.
- **`Requirement_Worksheet`** (skript 026) je hlavička: `Code`,
  `Description`, `Location_Code`, `Default_Order_Type`. Ručně se
  spravují v Setup → Nákup → Sešity požadavků; **kam která rezervace
  padá, ale neurčuje sešit, nýbrž lokace** – viz níže.
- **Dva sešity na lokaci** (skript 032). `Location` nese
  `Worksheet_Code_Stock` a `Worksheet_Code_Urgent`. Prázdné pole
  znamená konvenci: `DILY-<lokace>`, respektive `RYCHLE-<lokace>`
  (`RequirementWorksheet.DefaultCodeFor(code, kind)`). Ptát se má
  **lokace**, ne konvence – `Location.WorksheetCodeFor(kind)`;
  `DefaultCodeFor` je odpověď jen pro lokaci, kterou se nikdo
  nezeptal, nebo která v číselníku vůbec není. Sešit vzniká **až při
  prvním použití** (`EnsureWorksheetAsync(locationCode, kind)`), takže
  dealer, který rychlou frontu nepoužívá, ji nikdy neuvidí; skladový
  sešit zakládá všem najednou `EnsureAllDefaultWorksheetsAsync`, protože
  někam padat musí každá běžná rezervace. Nový sešit dostane
  `Default_Order_Type` podle druhu: `ZAKAZ` skladový, `URGENT` rychlý
  (`DefaultOrderTypeFor`). Skript 032 vepsal stávajícím lokacím jejich
  dnešní `DILY-<lokace>` natvrdo, aby se chování nezměnilo ani kdyby se
  konvence v kódu později hnula.
- **`Requirement_Worksheet_Line`** (PK `Worksheet_Code` + `Line_No`)
  drží `Reserved_Quantity` (součet otevřených rezervací typu
  `Worksheet` na ten řádek), `Extra_Quantity` (co přidal nákupčí) a
  `Quantity` = součet obou. Obě cache se počítají **ze záznamů**,
  stejně jako všude jinde, a drží je `ReservationPosting`
  (`RecalculateWorksheetLineAsync`).
- **Řádek se hledá nebo zakládá** podle `Item_No` + `Location_Code`
  + `Purch_Order_Type` + navrženého dodavatele; shoda se **slučuje**
  a vezme si nejbližší `Needed_Date`. Navržený dodavatel:
  `Item.Vendor_No`, jinak dodavatel posledního **příjmu** té
  položky, jinak poslední nákupní objednávky, jinak nic. Cena jde
  z `ILinePriceService` (cíl `Unit Cost`), jinak z karty zboží.
  `Needed_Date` bere `Promised_Delivery_Date` hlavičky – prodejní
  **řádek** v CARDIS žádné datum nenese.
- **Zrušení rezervace řádek zmenší**, a když po přepočtu nezbude ani
  rezervované, ani „navíc“, a řádek vznikl z rezervace, **smaže ho**
  (`DropEmptyReservationLineAsync`). Řádky sešitu jsou pracovní
  data; historie zůstává v `Reservation_Entry`, které se nikdy
  nemažou. Řádek, kterému nákupčí dal `Extra_Quantity`, přežije.
- **Smazat řádek s rezervacemi nejde** (`Řádek má rezervace,
  nejdřív je zrušte v prodejních objednávkách.`) – slib se ruší tam,
  kde vznikl, na prodejní objednávce.
- **`Item.Vendor_No`** („obvyklý dodavatel“) je lookup na kartě
  zboží, plní se z `Item_Master` při zakládání z katalogu a skript
  026 ho jednorázově doplnil stávajícímu zboží.
- **Setup → Sklad → Lokace** (`LocationsController`, skript 032) je
  jediná stránka, kde se lokace vůbec spravují – a spravuje jen tohle
  nastavení. Samotné lokace se **zakládají skriptem**: visí na pobočce
  a jsou pojmenované v uživatelích, dokladech i číselných řadách, takže
  vymyslet novou z webového formuláře je větší rozhodnutí než tahle
  stránka. Pole sešitů je `<input list>` nad `<datalist>` – rozbalovací
  nabídka sešitů **té lokace**, která zároveň bere kód, jaký ještě
  nikdo nepoužil. Jediný `datalist` v CARDIS; lookup to neumí, protože
  `LookupMode` zná jen našeptávač a `select`, a ani jeden nepřijme
  hodnotu mimo číselník. Odmítne se kód delší než 20 znaků, **sešit cizí
  lokace** (nasměrovat Brno do pražské fronty si nikdo nevšimne, dokud
  díly nedorazí do špatného skladu) a **týž kód v obou slotech**.
- **Stránka** `RequirementWorksheet/Index` (menu Nákup) je hustá
  tabulka s editovatelnými sloupci, filtry (sešit, dodavatel včetně
  prázdného, typ objednávky, **lokace**, zboží), souhrnem podle
  dodavatele přes **celý sešit** a zvýrazněním řádků bez dodavatele.
  Odkaz u „Rezervováno“ ukáže, které prodejní objednávky na řádek
  čekají. Otevírá se na **skladovém** sešitu lokace uživatele
  (`DefaultWorksheetOfAsync`) – do rychlé fronty se chodí schválně, ne
  se do ní padá.
- **Filtry si stránka pamatuje po dobu relace** (`AddSession`
  v `Program.cs`, klíče `worksheet.filter.*`). Rozhoduje se podle
  `Request.Query.ContainsKey`, ne podle prázdné hodnoty: filtr, který
  požadavek **nejmenuje**, se vrátí ze session, kdežto **jmenovaný
  a prázdný** se zruší – to jsou dvě různé odpovědi a jen jedna z nich
  znamená „ukaž mi všechno“. Proto má stránka tlačítko *Zrušit filtr*,
  které vyjmenuje všechny boxy prázdné. V session nic podstatného
  neleží: vypršení stojí uživatele filtr, ne data.
- **Zpracování na nákupní objednávky** (skript 027,
  `RequirementWorksheetProcessing`). Zaškrtávátka u řádků žijí jen
  v prohlížeči – co je zaškrtnuté, jede s akcí, a tlačítko to říká
  dopředu („Vytvořit objednávku (3 označené)“, bez zaškrtnutí
  „Vytvořit nákupní objednávku (všechny: 12)“); sloupec v DB by
  z pomíjivého výběru udělal data. **Bez zaškrtnutí se zpracují
  všechny řádky aktuálního filtru**, ne celý sešit: „všechny“ musí
  znamenat to, co nákupčí vidí, jinak se objeví objednávka pro
  dodavatele, na kterého se nikdo nedíval. Filtr proto jede
  s akcí jako skrytá pole a `ScopeAsync` z něj vyrobí **vyjmenovaný**
  seznam čísel řádků – náhled i potvrzení pak pracují s toutéž
  konkrétní množinou.
  `ProcessPreview` nejdřív ukáže, kolik objednávek vznikne a co se
  přeskočí (chybí dodavatel, dodavatel blokovaný, nulové množství,
  chybí nebo je blokované zboží) – přeskočený řádek ostatní nebrzdí
  a zůstane v sešitu. `Process` pak seskupí podle **dodavatele +
  lokace + typu objednávky**, a každá skupina je **jedna objednávka
  v jedné transakci**: hlavička běžnou cestou (`NumberSeriesService`
  podle pobočky a lokace, `IDocumentDefaultsService` na výchozí
  hodnoty dodavatele), řádky typu `Item` běžným doplněním z karty
  zboží, převod rezervací, smazání zpracovaných řádků. Spadne-li
  jedna skupina, vrátí se jen ona.
- **Převod rezervací:** záznam `Worksheet` se uzavře (`Closed`, kdo
  a kdy) a vznikne nový `PurchaseLine` `Open` se stejným zdrojem
  a množstvím, `Supply_Document_No`/`Supply_Line_No` na nový řádek
  a `Parent_Entry_No` na ten uzavřený. Součet na prodejním řádku se
  tím nemění, jen se stěhuje. **`Extra_Quantity` se nepřevádí** –
  zůstane na nákupním řádku jako volné množství pro sklad, takže
  další `Auto` rezervace ho najde.
- **Souběh:** řádek se po zamčení (`LockWorksheetLinesAsync`, stejné
  pořadí zámků jako `IReservationService`) načte znovu; pokud už
  není nebo se přesunul do jiné skupiny, vypíše se „Řádek už byl
  zpracován.“ a přeskočí. Dvojklik tedy objednávky nezdvojí ani bez
  JS – klient jen navíc zablokuje druhé odeslání. Deadlock (1205)
  zopakuje transakci skupiny, max. 3×.
- **Viditelnost podle lokace:** bez `Data.AllBranches` vidí uživatel
  jen sešity svých lokací, a to i v Setupu – lookup lokace mu cizí
  lokaci stejně nenabídne, takže cizí sešit by šel zobrazit, ale ne
  uložit.
- **Oprávnění:** `Purchase.Worksheet.View` a
  `Purchase.Worksheet.Edit` (ADMIN, PARTS_SALES a WAREHOUSE obojí;
  MANAGER `.View` svým blanket pravidlem).
  `Purchase.Worksheet.Process` má ADMIN, MANAGER a WAREHOUSE.
  Zpracování navíc **samo kontroluje `Purchase.Order.Edit`**: zakládá
  nákupní objednávku, a bez toho by jí šlo přes sešit udělat zadními
  vrátky. PARTS_SALES právo zpracovávat nemá, přestože nákupní
  objednávky zakládat smí – kdo má sešit plnit a kdo z něj nakupovat,
  je rozhodnutí zadání, ne techniky.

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
- **`Area` na dlaždici vyplň.** Prázdná není „bez zařazení“, ale
  vlastní skupina s prázdným nadpisem na konci rozcestníku – přesně
  tak tam skript 028 nechal matici účtování, než to spravil 029.
- `Menu_Item.Hidden` znamená „stránka má svůj řádek, ale menu ji 
  nekreslí“ – tak ze Setup skupiny zmizely jednotlivé položky, 
  aniž by se cokoliv mazalo; chodí se na ně přes rozcestník. 

## Dokladová karta: akční lišta a automatické ukládání
- Tlačítka dokladu jsou nahoře v jedné liště (sdílený partial 
  `Views/Shared/_DocumentActions.cshtml`, model 
  `DocumentActionsViewModel`): vlevo název a číslo dokladu, vpravo 
  stav ukládání a akce. Lištu zatím používá jen prodejní karta; 
  nákupní a servisní mají vlastní hlavičku `document-actions` a 
  zbytek tlačítek pod formulářem. 
- Jedno tlačítko kreslí `Views/Shared/_CardAction.cshtml` (model 
  `DocumentActionViewModel`) – odkaz, POST formulář, nebo totéž 
  tlačítko vypnuté s důvodem v tooltipu (`DisabledReason`). Používá 
  ho i lišta dokladu i karty kartoték, takže Smazat vypadá a chová se 
  všude stejně. `SkipSave = true` vyřadí akci z čekání na autosave 
  (maže se doklad, nemá smysl ho předtím ukládat). 
- Hlavička se ukládá sama. Formulář karty se označí tag helperem 
  `document-header="SaveHeader"` (+ `editable`, viz 
  `TagHelpers/DocumentHeaderFormTagHelper.cs`), který vyrenderuje 
  `data-document-header` a `data-autosave-url`; 
  `wwwroot/js/document-autosave.js` posílá každou změnu pole (change 
  i input, debounce 500 ms) na JSON endpoint `<Ctrl>/SaveHeader`. 
  Stav se píše do lišty (nebo vedle tlačítka Save): „Ukládám… / 
  Uloženo / Chyba při ukládání“. 
- Validace je stejná jako u plného postu (`ValidateLookupFieldsAsync`), 
  odpověď jen vrací chyby po polích – JS je vypíše do 
  `asp-validation-for` spanu a pole označí `is-invalid`. Pole, která 
  počítá server (Amount, Amount Including VAT, normalizované kódy 
  číselníků), se z odpovědi obnoví; pole, ve kterém se zrovna píše, 
  se nepřepisuje. 
- **Každý další POST formulář na kartě čeká na hlavičku** – řádky 
  (Add Line, Delete) i akce (Účtovat, Convert to Order, Post). 
  Nejdřív se dokončí rozpracované uložení a když selže, akce se 
  neprovede. Nic se kvůli tomu neoznačuje; opt-in přes 
  `data-requires-save` byla právě ta chyba, kvůli které formulář 
  řádku odešel dřív a hlavička se nikdy nedostala do DB – karta se 
  pak vrátila z DB bez toho, co uživatel nahoře napsal. Vyřadit 
  formulář jde `data-requires-save="false"`. Dotaz na potvrzení 
  patří do `data-confirm`, ne do inline `onsubmit`. Na stránkách bez 
  autosave se na `data-confirm` ptá delegovaný listener ve 
  `wwwroot/js/site.js`; ptá se jen tehdy, když událost ještě nikdo 
  nezrušil, takže na dokladové kartě (kde se ptá autosave) ani u 
  formuláře s vlastním `onsubmit` nepadne dotaz dvakrát. 
- Needitovatelný doklad (Status `Converted`) nedostane URL pro 
  autosave, takže se nespustí; `SaveHeader` ho navíc odmítne s 409. 
- **Hlavička se vždy čte z DB a zapisují se jen pole, která post 
  opravdu přinesl.** Společný základ `DocumentCardController` 
  (předek Purchase/Sales/Service controlleru) dává 
  `PostedHeaderFields()` – `posted.Has("Pole")` se ptá, jestli pole 
  ve formuláři vůbec přišlo. Post, který o dodavateli nic neříká, 
  ho nemění (ani kontrola „dodavatele už nelze změnit“ se 
  nespustí); pole přišlé prázdné je uživatelovo vymazání. Pole, 
  která karta zamyká (`No.`, Branch, Location, Amount, Amount 
  Including VAT, Order/Quote No.), se z formuláře nekopírují vůbec. 
  Stejnou cestou jde plný post `Card` i JSON `SaveHeader`. 
- Tentýž základ dává i tvar odpovědi autosave endpointu 
  (`HeaderSaved` / `HeaderInvalid` / `HeaderRefused` / 
  `HeaderMissing` / `HeaderLocked`), takže všechny karty odpovídají 
  stejně. 
- Novou kartu na to napojíš trojicí: lištu postav do 
  `DocumentActionsViewModel`, formuláři dej 
  `document-header="SaveHeader"` a controller poděď z 
  `DocumentCardController`. Napojené jsou nákupní, prodejní 
  i servisní karta. 
- Prodejní **objednávka** má od úlohy s kostrou vlastní rozvržení – 
  viz „Kostra dokladu „hlavička + řádky““ níž. Všechno z této 
  kapitoly (autosave, `_CardAction`, `PostedHeaderFields`) pro ni 
  platí dál, mění se jen rozvržení a způsob ukládání řádků. 

## Kostra dokladu „hlavička + řádky“ (zatím prodejní objednávka)
- Prodejní **objednávka** se kreslí jinou cestou než ostatní prodejní
  doklady: `Card` se po načtení modelu rozdělí a pro `Document_Type
  == "Order"` vrátí `Views/SalesInvoiceHeaders/OrderCard.cshtml`.
  Nabídka, faktura a dobropis dál jedí původní `Card.cshtml`, stejně
  jako nákupní a servisní karty – kostru přebírá jeden doklad po
  druhém a stará view zůstává nedotčená.
- Sdílené díly jsou v `Views/Shared/Documents/`:
  `_DocumentTitleBar.cshtml` (název, štítek stavu, lišta akcí),
  `_DocumentActionList.cshtml` (jen tlačítka lišty, aby šla po akci
  překreslit), `_DocumentLines.cshtml` (tabulka řádků i s vkládacím
  řádkem) a `_DocumentLineCover.cshtml` (buňka krytí). Modely k nim
  jsou v `ViewModels/DocumentCardViewModels.cs`
  (`DocumentTitleBarViewModel`, `DocumentStatusChip`,
  `DocumentLinesViewModel`, `DocumentFact`). Nákupní objednávka je
  naplní dodavatelem a vlastními akcemi, nic se kvůli tomu nekopíruje.
- Panel (bílá karta s nadpisem, volitelně sbalitelný a ukotvený)
  kreslí tag helper `<document-panel title= collapsible= storage-key=
  sticky= collapsed=>` (`TagHelpers/DocumentPanelTagHelper.cs`).
  Je to tag helper, ne partial: partial neumí dostat obsah jako
  parametr, musel by dostat model popisující každé pole.
- **Akce dokladu patří nahoru, akce řádků nad tabulku.** Vytvořit
  fakturu, Smazat a Zpět na seznam jsou v titulní liště; Přidat
  řádek, Vydat (Vydat vše dostupné / Vydat vybrané / Vrátit vše /
  Vrátit vybrané), Rezervovat (Automaticky / Jen sklad / Jen sešit /
  Jen sešit – rychlý / Zrušit) a případné další patří do lišty nad
  řádky. Lišta je seznam `DocumentActionViewModel`, takže přidat
  tlačítko znamená přidat položku - kromě Vydat a Rezervovat, které
  jsou rozbalovací tlačítko napsané přímo v `OrderCard.cshtml`, ne
  přes tenhle seznam (potřebují vlastní formulář se zaškrtnutými
  řádky a vlastní potvrzovací text, který `DocumentActionViewModel`
  nenese).
- **Účtovat se rozpadlo na dvě věci, protože dřív dělalo dvě věci
  najednou.** Dřívější tlačítko Účtovat na prodejní objednávce
  otvíralo `PostOrder` - dialog, který uměl vydat zboží, vyfakturovat
  už vydané, nebo obojí najednou (`PostOrderAsync` → volitelně
  `SalesShipmentPostingService.ShipAsync`, pak volitelně
  `CreateInvoiceFromShipmentsAsync`). Výdej teď má vlastní tlačítko
  (Vydat, viz níž) a billing zatím nemá kam jinam jít, než zůstat na
  `PostOrder` - proto v titulní liště zůstává **Fakturovat
  (dočasně)**, stejná akce, stejná URL, jen přejmenovaná, aby bylo
  vidět, že je to provizorium do doby, než vznikne skutečné
  "Vytvořit fakturu" (teď jen vypnuté tlačítko s popiskem
  "Připravujeme" - `DisabledReason` na `DocumentActionViewModel`,
  stejný mechanismus jako u Smazat, když to zakazuje `IDeletionGuard`).
  Fakturovat (dočasně) proto pořád umí i vydat zboží ze svého
  dialogu (nic se mu nebralo) - není to cesta, kterou se dnes chodí,
  ale škodit nemůže, protože volá tutéž `ShipAsync`.
- **Vydat**: split button vedle Rezervovat, stejný vzor (hlavní
  tlačítko + šipka s nabídkou), ale s potvrzovací lištou navíc -
  Rezervovat se ptá rovnou obecnou větou, Vydat napřed spočítá plán
  (`PreviewShip`, nic nezapisuje) a zeptá se na něj konkrétně: počet
  řádků, celkové množství, přeskočené řádky s důvodem. Teprve
  potvrzení pošle `Ship`, který plán spočítá znovu (sklad se mezi
  dotazem a potvrzením mohl hnout) a předá `ShipAsync` - FIFO,
  přednost rezervovaným vrstvám, zámky, retry na deadlock, nic z toho
  se neobchází.
  * `SalesInvoiceHeadersController.BuildShipPlanAsync` je to
    jediné místo, které rozhoduje, kolik se z které řádky vydá:
    min(zbývá vydat, dostupné), kde dostupné bere `Vydat vše` ze
    všech řádků a `Vydat vybrané` jen ze zaškrtnutých
    (`[data-reserve-line]`, sdílené s Rezervovat - oddělený sloupec
    checkboxů by to samé rozhodnutí "co je na téhle objednávce
    zboží" duplikoval). Dvě řádky na stejnou položku a lokaci sdílí
    jednu volnou zásobu - `BuildShipPlanAsync` ji drží v běžícím
    součtu, přesně jak to před zápisem ověřuje
    `SalesShipmentPostingService.CheckStockAsync`, jinak by si plán
    mohl naplánovat totéž zboží dvakrát a `ShipAsync` by to pak
    celé odmítl.
  * Popisek hlavního tlačítka ("Vydat (dostupné: 3 z 4 řádků)") je
    spočítaný na serveru (`ShipCountsAsync`) při vykreslení karty i
    po každém Vydat (`shipAvailable`/`shipOutstanding` v odpovědi,
    `swapShipAvailability` v JS); "Vydat vybrané (N)" je naopak čistě
    klientské počítadlo zaškrtnutých - viz `retitle()`.
  * Štítek stavu vedle titulku (Částečně vydáno / Vydáno) se mění
    jen vydáním, ne přidáním/smazáním řádku, a `_DocumentTitleBar`
    ho proto nekreslí s `actionsHtml`, ale samostatně: `[data-doc-status]`
    obaluje čip, odpověď nese `statusText`/`statusVariant`,
    `swapStatus` v JS ho přepíše (nebo nechá být, když odpověď o
    stavu nic neříká - jinak by každá jiná akce na kartě čip smazala).
  * Vrátit vše / Vrátit vybrané jsou v nabídce vidět, ale `disabled`
    s titulkem "Připravujeme" - dobropisy k výdeji zatím neexistují,
    tlačítka jen značí, kam by jednou patřily.
- **Tisk výdejky** (`SalesShipmentsController.Print`, `Views/SalesShipments/Print.cshtml`)
  je svoje vlastní HTML stránka, ne kus karty: `Layout = null`, žádné menu ani horní
  panel, jediné CSS je sdílené `wwwroot/css/print-document.css`, žádný JavaScript
  obsahu (dvě tlačítka toolbaru - Vytisknout/Zavřít - jsou to jediné `<script>`-like
  chování na stránce, a to inline `onclick`, ne modul). Právo je stejné jako na celý
  archiv (`Sales.Shipment.Post` drží celou `SalesShipmentsController` na třídě),
  neexistující číslo odpovídá 404 s textem, ne prázdnou stránkou.
  * Záhlaví vlevo je od `ICompanyInfoService.GetForPrintAsync()` - viz vlastní
    sekce **Údaje o společnosti** níž. Odběratel je `Sales_Shipment_Header.Sell_to_Customer_No`
    dotažený na `Customer` (jméno, `Address`, IČ, DIČ); dodací adresa a poznámka
    (řádky typu `Comment` na objednávce) se čtou přes `Order_No` z
    `Sales_Invoice_Header`/`_Line` - je to snímek dokladu v době vydání, ne
    aktuální karta zákazníka. Lokace a pobočka (`Branch.Description`,
    `Location.Description`) zůstávají ve faktech vpravo - jedna společnost může
    mít víc poboček, ale jen jedny údaje o sobě.
  * `@page { size: A4; margin: 15mm }` a `.print-table thead { display:
    table-header-group }` + `tr { break-inside: avoid }` dělají, co se na stránce
    s mnoha řádky čeká - záhlaví tabulky se opakuje, řádek se nepřelomí. Patička
    s číslem výdejky je `position: fixed` (to repertuje na každé vytištěné straně
    ve všech běžných enginech); "Strana X z Y" je navíc napsáno jako
    `@page { @bottom-right { content: counter(page) " z " counter(pages) } }` -
    správně podle specifikace, ale obyčejný tisk z prohlížeče (Ctrl+P i jeho
    print-to-PDF) `@page` margin-box obsah nekreslí vůbec, takže se to reálně
    projeví, až tenhle HTML/CSS pár uvidí skutečný paged-media engine. Proto je
    v `print-document.css` zdůvodněno oběma větami najednou, ne jen jednou z nich.
  * Stejný soubor `print-document.css` je myšlený pro každý příští tiskový doklad
    (fakturu, dobropis) - stejné třídy (`print-sheet`, `print-header`,
    `print-parties`, `print-box`, `print-table`, `print-footer`), stejný `@page`.
    Až přibude generování PDF, vezme si přesně tuhle stránku (stejné HTML, stejné
    CSS) a nebude muset nic kreslit znovu - to je důvod, proč stránka nezávisí na
    JavaScriptu pro obsah a proč je `ShipmentPrintViewModel` čten vždy predem v
    controlleru, ne dopočítáván ve view.
  * Tisk se spouští ze tří míst na stejné URL (`SalesShipments/Print?no=...`,
    `target="_blank" rel="noopener"`): z `_ShipSummary.cshtml` (panel po Vydat,
    jen když `ShipmentNo` není null), z modré `LineNotice` zprávy na kartě
    objednávky (`TempData["LineNoticeShipmentNo"]` nese číslo vedle textu zprávy,
    protože zpráva samotná je čistý text) a z archivu (`Index.cshtml`,
    `Card.cshtml`). Klik na Tisk v panelu panel zároveň schová - `[data-dismiss-card]`,
    delegovaný listener v `document-card.js` (`initDismissCards`), ne request na
    server: stejně jako refresh dnes nechá "Výdejka SH-..." zmizet, jen bez čekání
    na refresh.
- **Údaje o společnosti** (`Company_Information`, Setup → Obecné → Údaje o
  společnosti, `CompanyController`, `Views/Company/Index.cshtml`) je jediný
  řádek pro celou aplikaci - `Primary_Key nvarchar(10)`, jediná platná hodnota
  `''`, stejná konvence jako BC singleton tabulky. Bez cizích klíčů schválně:
  `Country_Code` není vázaný na `Country`, aby šlo uložit, co je na vizitce,
  i když zrovna není v číselníku.
  * Čte ji výhradně `ICompanyInfoService` (`Services/CompanyInfoService.cs`) -
    žádný budoucí tiskový doklad (faktura, objednávka) nemá sahat do
    `Company_Information` přímo. `GetForPrintAsync()` vrací hotový
    `CompanyPrintInfo` (jméno, adresní řádky už rozpadlé a bez prázdných,
    IČ, DIČ, telefon, e-mail, web, poznámka k zápisu, cesta k logu) -
    *a zvlášť* bankovní pole (`BankName`/`BankAccountNo`/`SwiftCode`), protože
    ne každý doklad je smí tisknout (výdejka ne, faktura ano).
  * Práva `Setup.Company.View`/`Setup.Company.Edit` - vzor
    `GeneralPostingSetupsController`: View na třídě, Edit jen na POST akci.
    Karta bez Edit práva vykreslí stejná pole jako `readonly` a schová
    Uložit i Načíst z ARES, místo aby je nekreslila - řádky se tím nehýbou.
  * **Načíst z ARES funguje beze změny kódu.** `wwwroot/js/ares-lookup.js` píše
    podle `id` (`Name`, `RegistrationNo`, `VATRegistrationNo`, `AddressLine1`,
    `PostCodeCode`, `City`, `CountryCode`), ne podle jména modelu - karta
    společnosti má pole `Registration_No` apod. (s podtržítkem, jak chce
    zadání), ale `asp-for="Registration_No" id="RegistrationNo"` dá poli
    `name` z modelu a `id` pro sdílený skript zároveň, beze zbytku shodně se
    zákaznickou kartou.
  * Logo je jen cesta (`Logo_Path`, text pod `wwwroot`, např.
    `uploads/logo.png`) - žádný upload, karta ji jen uloží. Stejně dobře
    poslouží budoucímu `<img src="...">` na tiskové stránce i HTML→PDF
    převodu, bez nutnosti ukládat binární data.
  * **Migrace s diakritikou se MUSÍ pouštět s `-f 65001`** (viz Práce s DB
    níž) - tahle byla ten případ, který to dokázal: `MERGE dbo.Permission`
    s `N'Údaje o společnosti...'` spuštěný obyčejným `sqlcmd -i soubor.sql`
    uložil `Area` o znak delší, než má být (`LEN('Obecné')` mělo vyjít 6,
    vyšlo 7) - dlaždice v Setupu se pak vůbec neseskupila tam, kam měla.
    Oprava byla pustit tutéž migraci znovu s `-f 65001`; `MERGE` existující
    řádek přepsal správně. Dřívější migrace v týhle sérii either neměly nový
    český text v `N'...'` literálu, nebo jim to vyšlo - tahle poznámka je
    sem proto, aby příští migrace s katalogovým textem tu sázku už nebrala.
- **Ukládání řádků bez načtení stránky.** Přidání, úprava, smazání
  řádku i rezervace jdou přes `fetch` s hlavičkou
  `X-Requested-With: fetch`; server pozná dotaz přes
  `PartialRendering.IsFetchRequest()` a místo přesměrování vrátí JSON
  s překresleným fragmentem (`RenderPartialToStringAsync`). Bez JS
  tytéž akce dál posílají formulář a končí přesměrováním na kartu –
  žádný zvláštní endpoint pro AJAX nevznikl.
  * `AddLine`, `DeleteLine` a `Reserve` vracejí celou tabulku
    (`html`), součty hlavičky a překreslenou lištu akcí
    (`actionsHtml`) – zrušení poslední rezervace je právě ta změna,
    po které Smazat zase jde.
  * `UpdateLine` (nová akce pro úpravu buňky) vrací jen to, co se
    změnilo: částku řádku, součty a buňku krytí. Tabulka se
    nepřekresluje, takže kurzor zůstane, kde byl.
  * **Při odmítnutí se fragment nepřekresluje vůbec** – rozepsané
    hodnoty by jinak zmizely. Hláška jde nad tabulku, buňka dostane
    `is-invalid`.
- Klient je `wwwroot/js/document-card.js` + `wwwroot/css/document-card.css`
  (oboje v `_Layout.cshtml` pro celou aplikaci). JS řeší: ukotvení
  (výšky horní a titulní lišty se měří a zapisují do CSS proměnných,
  protože název se v úzkém okně zalomí), sbalování panelů
  (`localStorage`, vše v `try/catch`), obnovu pozice scrollu po plném
  načtení (`sessionStorage`, ukládá se na `submit` i `pagehide`),
  rozsah u tlačítek („3 označené“ / „všechny: 12“), Enter ve
  vkládacím řádku a ochranu proti dvojímu odeslání.
- **Ptá se na stránce, ne přes `window.confirm`.** Lišta
  `[data-lines-confirm]` nad tabulkou. Listener na submit je
  v **capture** fázi, aby doběhl dřív než delegovaný `data-confirm`
  ve `site.js` – jinak by se uživatel ptal dvakrát.
- Formulář hlavičky je `display: contents` (`.cardis-doc-header-form`):
  ukotvený panel se drží jen uvnitř svého rodiče a formulář vysoký
  jako dva panely by ho pustil, jakmile začnou řádky.
- Tabulka řádků má `table-layout: fixed` a `min-width`; když se
  nevejde, posouvá se ve svém kontejneru (`.cardis-table-scroll`
  s `overflow-x: auto` **a `contain: paint`** – samotné `overflow-x`
  v Chromu nestačí, široká tabulka protlačí celou stránku). Sloupce,
  které se do řádku nevejdou (skupina zboží, DPH skupina, lokace),
  jsou v rozbalovacím detailu řádku.
- Buňka „Rezervace a krytí“ používá hotové
  `ReservationCoverageService.BadgeFor`; `Variant` je od této úlohy
  název CARDIS štítku (`stock` zelený, `transit` modrý, `worksheet`
  žlutý, `none` červený, `mixed` šedý), ne bootstrapovská přípona.
- **Typ a Číslo se na hotovém řádku needitují.** Změnit je znamená
  přepočítat všechna doplněná pole a znovu ověřit sliby na řádku;
  řádek se přetypuje smazáním a novým zadáním.
- Výchozí hodnoty nového dokladu: `Document_Date` = dnešek a
  `Salesperson_Code` podle přihlášeného uživatele se zapisují už při
  založení (`CreateDocumentAsync`), ne až při prvním uložení.
- Sloupec **Sleva %** (`Line_Discount_Percent`, migrace 033) je na
  prodejním řádku nový – `Purchase_Line` ho měl, ale v CARDIS ho nic
  nepoužívalo. Částka = množství × cena × (1 − sleva/100); prázdná
  sleva nechá dosavadní řádky beze změny. Kopíruje se i do
  zaúčtovaného řádku.
- **Aplikační rám: posouvají se jen řádky.** Doklad se nechová jako
  dlouhá stránka. Karta si o rám řekne `ViewData["DocumentFrame"] =
  true`, `_Layout.cshtml` podle toho dá třídu `cardis-framed` na
  `<html>` **i** `<body>` (na kořeni rozhoduje, jestli smí rolovat
  okno – se třídou jen na `body` stránka pořád povolila pár desítek
  pixelů a titulek sjel pod horní panel) a zbytek je CSS:
  * menu je vysoké na celé okno a posouvá se samo (`overflow-y: auto`);
    v režimu `rail` má `overflow: visible`, jinak by ořízlo vysouvací
    panel skupiny,
  * pravý sloupec `.cardis-content` je svislý flex a zároveň záchranný
    scroll; titulek a hlavička v něm zůstávají ukotvené
    (`position: sticky`, odsazení se počítají od vršku sloupce),
  * panel s atributem `grow="true"` (jen jeden na kartu – Řádky) si
    vezme zbytek výšky, `min-height: 17rem`. Lišta akcí a záhlaví
    sloupců stojí mimo scroll kontejner, `thead` je `sticky top`
    a vkládací řádek `sticky bottom`, takže oba zůstanou vidět
    i u 30+ řádků.
  * Když se ukotvené části nevejdou (nízké okno, rozbalený panel),
    tělo řádků si drží minimum a začne se posouvat pravý sloupec –
    sbalení hlavičky je to, co místo vrátí.
  * **Pod 1100 px šířky nebo 700 px výšky se rám vypne** a stránka se
    posouvá postaru.
- Rámeček ukotveného `thead` je `box-shadow: inset`, ne `border`:
  u `border-collapse: collapse` se okraj ukotvené buňky nevykreslí.
- **Hlavička je dva řádky, ne mřížka** (`.cardis-field-row`): první
  nese fakta (Číslo dokladu, Pobočka, Lokace, Prodejce, Datum
  dokladu, u objednávky z nabídky i odkaz na ni), druhý to, co jde
  měnit (Zákazník, IČ, DIČ, Platební podmínky, Způsob úhrady, Měna).
  První pás se čte jako věta: popisek a hodnota vedle sebe oddělené
  dvojtečkou („Číslo dokladu: SO00031   Pobočka: Praha“), každá
  položka široká podle svého textu – prázdné kolonky nad hodnotami
  braly výšku a nic neříkaly. **Stejně se čtou i pole**: třída
  `cardis-inline-fields` postaví popisek a vstup vedle sebe
  s dvojtečkou a šířku dá vstupu přes `--ctl` (`cardis-ctl-date`
  7.5rem, `cardis-ctl-currency` 4.5rem…), ne celé položce – popisek
  si vezme, co potřebuje, a víc se nic neroztahuje. Druhý pás
  hlavičky je tak na jednom řádku a panel „Účtování“ s devíti poli
  na dvou; v užším okně se zalomí.
  Šířky dávají třídy `.cardis-w-*` podle obsahu (měna 90 px);
  píšou se jako `flex-basis`, a základní pravidlo proto nastavuje
  `flex-grow`/`flex-shrink` zvlášť – zkratka `flex` by `flex-basis`
  přebila a pole by se smrskla na šířku textu. Výška pole je
  `--cardis-field-h: 32px`: 40 px byl klikací box, ne čtecí, a
  v hlavičce ubíral řádkům skoro 50 px.
- **Nic se na kartě neopakuje dvakrát.** Jméno zákazníka je jen
  v titulku (pole `Sell_to_Customer_Name` zůstalo jako `hidden` –
  lookup do něj píše, titulek ho čte, uložení ho posílá), stav jen
  jako štítek u titulku, číslo dokladu jen v hlavičce. Číslo se
  i tak posílá skrytým polem: je `[Required]` a bez něj `SaveHeader`
  odmítne uložit cokoli.
- Panel „Účtování a další údaje“ startuje **sbalený** a po rozbalení
  nese jen Datum účtování, Datum splatnosti, Přislíbené dodání
  a tři účetní skupiny. Prodejce a Datum dokladu jsou v hlavičce jako
  text, takže je dnes nelze na kartě změnit; `Purch_Order_Type`
  zůstává v modelu s výchozí hodnotou, jen se na prodejní objednávce
  nekreslí.
- **IČ a DIČ patří zákazníkovi, ne dokladu** (`Customer.RegistrationNo`,
  `Customer.VATRegistrationNo` – `Customer` je výjimka z podtržítkové
  konvence). Karta je jen zobrazuje; při změně zákazníka je přepíše
  `document-defaults.js` podle `data-party-fact="<klíč>"` z odpovědi
  `/Defaults/Customer`. Stejný mechanismus použije kterákoli další
  karta.
- **Částky česky.** `ViewModels/DocumentMoney.cs` je jediné místo,
  kde se číslo píše: `Amount` („33 024,00“), `WithCurrency`
  („33 024,00 Kč“ – CZK i prázdná měna znamenají Kč, jiný kód se
  vypíše, číselník měn CARDIS nemá), `Quantity`, `Price`. Server
  posílá hotový řetězec i v odpovědi na `fetch`, aby překreslený
  součet vypadal stejně jako ten vykreslený se stránkou.
  **Neplatí pro `<input type="number">`:** ten přijímá jen invariantní
  tvar, takže editovatelné buňky Množství, Cena a Sleva drží
  `0.##` / `0.####` (prohlížeč je sám zobrazí s desetinnou čárkou,
  jen bez mezer v tisících).

### Jednotné ovládací prvky
Jedna definice pro všechno, do čeho se v dokladu píše nebo co se dá
zmáčknout – v `wwwroot/css/document-card.css`, pod `.cardis-doc`,
takže ji dostane každý doklad, který kostru převezme, ne jedna
stránka. **Žádné úpravy po jednotlivých polích a žádné `!important`.**
- `--doc-control-height: 34px`, `--doc-control-font: 14px`,
  `--doc-control-radius: 6px`, `--doc-control-border`,
  `--doc-control-padding-x`, `--doc-control-label: 13px`.
  `box-sizing: border-box` u všech. Rodina i velikost písma se
  u `input[type=date]` a `select` **vyjmenovávají**: Chrome je
  u nich nedědí a bez toho má datum jiné písmo než text vedle něj.
- Hustá tabulka řádků má `--doc-control-height-dense: 28px`.
  Pravidlo zní „v jednom řádku stejně“, ne „všude stejně vysoké“ –
  buňka tabulky si navíc nechává rámeček průhledný, dokud na ni
  nejde myš nebo kurzor; mřížka orámovaných boxů je přesně to,
  čemu se hustá tabulka vyhýbá.
- **Lookup je jeden spojený prvek**: pole a lupa mají tutéž výšku,
  lupa je čtvercová (`width: var(--doc-control-height)`), mezi nimi
  je jediný rámeček (`border-left-width: 0`) a zaoblení jen zvenku.
  Seznam našeptávače stojí v markupu **před** tlačítkem – je
  `position: absolute`, takže na vzhled nemá vliv, ale Bootstrap
  zaobluje podle `:last-child` a s listem za tlačítkem vycházela
  lupa hranatá z obou stran.
- **Šířku lookupu určuje kód, ne stylopis.** `LookupTagHelper` dává
  poli `size` podle délky hodnoty (minimum 8) a `lookup.js` ho při
  psaní dorovnává; CSS říká jen `min-width: var(--ctl)`, tedy pod
  co se pole nesmí zmenšit.
- **Výběry se neořezávají**: v `cardis-inline-fields` mají
  `width: auto`, takže je roztáhne nejdelší volba a řádek se radši
  zalomí. „TUZEMSKO - Tuzemsti zakaznici“ i „21 - Základní sazba
  21 %“ se tak vejdou celé i při 1280 px.
- Popisky 13 px šedě, hodnoty 14 px, položky řádky zarovnané na
  `align-items: center`.

## Levé menu: pruh ikon nebo plná šířka
- `Views/Shared/Components/NavMenu/Default.cshtml` kreslí skupiny
  jako `[data-nav-group]` s tlačítkem a vysouvacím seznamem. Ikonu
  skupiny dává `NavMenuViewComponent.GroupIcon` (Sklad, Prodej,
  Nákup, Vozidla, Kartotéky, Servis), skupina bez názvu s jedinou
  položkou (Setup) se kreslí jako samostatný odkaz.
- `.cardis-shell` nese `data-nav="full" | "rail"`. V režimu `rail` má
  pruh 56 px, popisky se schovají a seznam skupiny se otevře jako
  plovoucí panel (`:hover`, `:focus-within` nebo `aria-expanded`).
  Volbu si pamatuje `localStorage` (`cardis.nav.width`). Pod 992 px
  se pruh vypne a menu se chová jako dřív.
- V aplikačním rámu má menu vlastní svislé posouvání a nikdy se
  neposouvá s obsahem; v režimu pruhu zůstává `overflow: visible`,
  aby vysouvací panel skupiny nebyl oříznutý.

## Mazání (karty, doklady, řádky)
- Cizí klíče v databázi nejsou, takže integritu při mazání hlídá 
  kód, a hlídá ji **jedno místo**: `Services/DeletionGuard.cs` 
  (`IDeletionGuard`). Karta se ho ptá, než nakreslí tlačítko, akce 
  se ho ptá znovu uvnitř transakce, která maže – ruční POST tedy jde 
  stejnou kontrolou jako tlačítko. 
- Kartotéky: v registru má každý typ záznamu seznam míst, kde se může 
  používat (tabulka, sloupec, co z použití vypsat, případně filtr na 
  `Type`). Jeden dotaz vrátí počet i první tři příklady, takže se 
  nemohou rozejít: „Použito na prodejních dokladech (3): SO00012, 
  SO00015, SO00018 +1 další.“ Když karta nese `Blocked`, hláška 
  nabídne zablokování místo mazání (zákazník, dodavatel, zboží, 
  vozidlo; značka `Blocked` nemá). 
- Vlastní podřízené záznamy jdou s kartou: zákazníkovi a dodavateli 
  jeho `Address_link` a adresa, ale **jen pokud na ni nic jiného 
  neukazuje** (druhá karta, zbylý link, `Sell_to/Bill_to_Address_ID` 
  na dokladu) – sdílená adresa zůstane a log to poznamená. U zboží se 
  maže jen karta `Item`; `Item_Master` a jeho ceny zůstávají. 
- Doklady: smaže se jen rozpracovaný doklad, na jehož řádcích není 
  vydané, přijaté ani vyfakturované množství a na kterém nestojí 
  otevřená rezervace – ani vlastní (prodejní objednávka něco slíbila), 
  ani cizí (na nákupní řádek se rezervoval prodejní řádek; hláška pak 
  jmenuje prodejní doklad a řádek). Zkonvertovaný doklad 
  (`Status = Converted`) se nemaže. Řádek dokladu má tytéž podmínky na 
  úrovni řádku; po smazání řádku controller přepočte součty hlavičky. 
- Rozpracovanou nákupní fakturu s řádky navázanými na příjemky smazat 
  **jde** – množství se tím vrátí mezi dostupné k fakturaci, protože 
  dostupné množství se počítá z rozpracovaných faktur, ne z příznaku. 
  Totéž platí pro prodejní fakturu s řádky z výdejek. 
- Pravidla jsou společná: `CheckDocumentCoreAsync` / 
  `CheckLineCoreAsync` rozhodují nad `DocumentFacts`, které si tři 
  malé loadery přečtou z prodejní, nákupní a servisní tabulky. Rule 
  přidané pro jeden typ dokladu tedy nemůže chybět u jiného. 
  Servisní řádek nenese vydané ani vyfakturované množství (servis 
  účtuje vcelku), takže jsou tam vždy nuly. 
- Zámky: cílový řádek (karta nebo hlavička) se čte 
  `WITH (UPDLOCK, ROWLOCK)` a bere se **jako poslední** – nic za ním 
  nečeká. Pořadí zbytku je stejné jako v `ReservationPosting` (vrstvy, 
  nákupní řádky, prodejní řádky, řádky sešitu). Kontrola použití běží 
  při mazání `WITH (HOLDLOCK)`, takže je součástí transakce, a ne 
  odhadem těsně před ní; při vykreslování karty je bez hintu, aby 
  prohlížení nic nezamykalo. Deadlock (1205) celou transakci zopakuje 
  (`ReservationPosting.RetryOnDeadlockAsync`, max 3×). 
- Audit: `Deletion_Log` (`Id`, `Entity_Type`, `Entity_Key`, 
  `Description`, `Deleted_By`, `Deleted_Date`) dostane řádek ve stejné 
  transakci jako samotné smazání. Řádky smazané spolu s dokladem jsou 
  **jeden** záznam za doklad s jejich počtem v popisu. 
- Tlačítko Smazat je nahoře vpravo, `btn-outline-danger`, odlišené od 
  Účtovat; u řádku je to ikona koše. Všechno jde POSTem s CSRF 
  tokenem a `data-confirm` dialogem, který jmenuje záznam i následek. 
  Po smazání dokladu nebo karty jde přesměrování na seznam s hláškou. 
- Číselná řada se smazáním rozpracovaného dokladu **nevrací** – 
  v číslování vznikne mezera a tak to zůstane. 
- Oprávnění jde po vzoru `Oblast.Doklad.Akce`: dokladové 
  `Sales/Purchase/Service.<Typ>.Delete` (skript 016, doplněno 
  `Service.Quote.Delete` a `Service.Order.Delete`, které chyběly, 
  takže smazání řádku servisní nabídky a zakázky dosud nešlo vůbec) 
  a kartotéční `Customers.Delete`, `Vendors.Delete`, 
  `Master.Item.Delete`, `Vehicles.Delete` (skript 031). Značka jede 
  na `Setup.Vehicles.Edit` jako zbytek její karty. 
- Číselníky v Setupu si mazání řeší samy ve svém controlleru, ne přes 
  `IDeletionGuard`: jejich mřížky existovaly dřív a `Item_Group` je 
  navíc klíčovaný značkou a kódem, což jednoklíčový registr neumí. 
  Každý kontroluje použití (`Unit_of_Measure`, `Purch_Order_Type`, 
  `Item_Price_Category`, `Item_Sales_Price_Group`, `Item_Group`, 
  `Number_Series`, `Requirement_Worksheet`); řádky pravidel 
  (`Item_Sales_Price_Calc`, `Item_File_Price_Calc`, 
  `Number_Series_Line`, `Master_Value_Convert`, `Item_Master_Price`) 
  jsou listy, na které nic neukazuje, a kontrolu nepotřebují. 
- Vlastní kontrola má cenu jen tak dlouho, dokud o ní ví ten, kdo 
  přidá nový sloupec. Ověřování nad `ZAKAZ` ukázalo, že 
  `Purch_Order_Type` kontroloval jen cenová pravidla, a kód použitý 
  na čtyřech objednávkách a ve třech sešitech smazal bez hlásky; 
  `Unit_of_Measure` neznal řádky dokladů, `Item_Price_Category` 
  pravidla a `Item_Group` katalog výrobce. Doplněno podle 
  `INFORMATION_SCHEMA` — při novém sloupci s kódem číselníku patří 
  tabulka do příslušné kontroly, jinak se díra otevře znovu. 
- Hláška o použití jmenuje nejvýš čtyři místa (`PlacesShown`) a z 
  každého nejvýš tři záznamy (`SamplesShown`); zbytek shrne věta 
  „Použito i na dalších N místech." Vzorky i počty jsou `DISTINCT` 
  přes zobrazovaný sloupec, takže doklad, který zboží nese na pěti 
  řádcích, se počítá jednou. 
- Nadpis odmítnutí je ve čtvrtém pádě (`Caption`: „Zákazníka", 
  „Zboží"), hláška o smazání v prvním a ve správném rodě 
  (`Deleted`: „Zákazník {0} byl smazán.", „Zboží {0} bylo 
  smazáno."). Jeden řetězec na obojí nestačí. 
- Zaúčtované doklady se nemažou nikdy: `Posted_*`, příjemky 
  (`Purchase_Receipt_*`) ani výdejky (`Sales_Shipment_*`) tlačítko 
  nemají a jejich controllery žádnou mazací akci neznají. 

## Výchozí hodnoty z partnera (hlavička)
`IDocumentDefaultsService` je jediné místo, které ví, co si doklad
bere od zákazníka nebo dodavatele: skupiny (`General_Group_Code`,
`VAT_Group_Code`, posting group), platební podmínky a metodu, měnu,
u prodeje adresy, fakturačního zákazníka a prodejce, u nákupu
`Pay_to_Vendor_No` a splatnost.
- `ForCustomerAsync` / `ForVendorAsync` vrací **null pro neznámého
  i pro blokovaného** partnera. Blokovaný partner tedy nedoplní nic
  a volající se nemusí ptát dvakrát – proto se o blokovaného
  dodavatele opře i zpracování sešitu požadavků, když řádek
  přeskakuje.
- `ApplyToSalesHeaderAsync` / `ApplyToPurchaseHeaderAsync` mají
  `overwrite`: **true**, když partner právě změnil a doklad si má
  vzít jeho hodnoty celé; **false**, když se jen doplňuje prázdné –
  to chce uložení, import i zakládání dokladu ze sešitu požadavků
  nebo z příjemky. Rozdíl je v tom, čí rozhodnutí se nemá přepsat:
  ruční platební podmínka na rozepsaném dokladu ne, výběr jiného
  dodavatele ano.
- `ResolveVatPercentAsync` dá procento DPH z `VAT_Posting_Setup`
  pro dvojici skupin – řádek si ho ukládá, nepočítá se ve view.

### Plátce a kontakt na prodejní hlavičce
`Bill_to_Customer_No` / `Bill_to_Customer_Name` na hlavičce byly
odjakživa, jen je karta neukazovala; **Plátce** je teď pole v panelu
„Účtování a další údaje“. `Phone_No` a `E_Mail` přibyly migrací 034
na `Sales_Invoice_Header` i `Posted_Sales_Invoice_Header`, berou se
z `Address` (`PhoneNo ?? MobilePhoneNo`, `InvoicingEmail ?? Email`).
- **Plátce je zákazník, dokud někdo neřekne jinak.** Prázdný plátce
  se při uložení doplní zákazníkem, změna zákazníka plátce resetuje.
- Kdokoli je nakonec plátcem, má poslední slovo: `ApplyHeaderEditsAsync`
  po `ApplyToSalesHeaderAsync` přepíše jeho jménem, adresou, kontaktem
  **a `Customer_Posting_Group`** – a to i prázdnými hodnotami. Kontakt
  tedy neprochází přes `Pick`: ten nikdy neztratí hodnotu, což je
  u kódů správně, ale u kontaktu by nechalo e-mail jedné firmy na
  dokladu jiné.
- Kontakt napsaný ručně vydrží, dokud se nehne zákazník ani plátce.
- **Faktura se vystaví na plátce**: pohledávka jde na účet z jeho
  `Customer_Posting_Group` a `GL_Entry.Description` nese jeho číslo.
  Nemá-li skupinu, účtování to řekne – raději než aby dluh potichu
  padl na účet kupujícího. Převod nabídka → objednávka → faktura
  plátce i kontakt přenáší.

### Záměna partnera na rozepsaném dokladu
`CustomerChangeVerdictAsync` (prodej) vrací buď odmítnutí, nebo
varování, nebo nic. Pravidlo: **řádky samy o sobě záměnu nebrání.**
Byly oceněné cenovou skupinou a slevami původního partnera, což je
důvod uživatele upozornit, ne mu to zakázat – prodej napsaný pod
špatným zákazníkem je běžný překlep a zakládat kvůli němu nový
doklad je drahé.
- **Odmítnuto** je to, co už je zaúčtované: řádek s nenulovým
  `Quantity_Shipped` nebo `Quantity_Invoiced`. Výdejka a faktura jsou
  vystavené na partnera z hlavičky a nesou ho i skladové a účetní
  zápisy. Hláška jmenuje první takový řádek a kolik je vydáno nebo
  fakturováno, u více řádků přidá „a dalších N“.
- **S varováním** projde doklad, který má řádky, ale nic z nich
  zaúčtovaného: hlavička si vezme hodnoty nového partnera celé
  (`overwrite: true`) a `RecalculateLinePricesAsync` hned po tom
  přeceňuje řádky typu Item podle **plátcovy** `Item_Sales_Price_Group`
  (`LinePriceService.ForLineAsync`); ruční `Line_Discount_Percent`
  na řádku zůstává, protože to je sleva uživatele, ne ceníku.
- Cenová skupina sama (`Sales_Invoice_Header.Item_Sales_Price_Group`,
  stejně na `Posted_Sales_Invoice_Header`) je uložený sloupec, ne
  dotaz za běhu – stejně jako `Purch_Order_Type`. Plní ji výhradně
  `ApplyHeaderEditsAsync` z toho, kdo je zrovna plátce, takže se mění
  jak při záměně zákazníka (ten posouvá plátce), tak při záměně
  samotného plátce (zákazník zůstává). `SalesPriceGroupAsync` ji pak
  jen čte z hlavičky – nikoho se už neptá.
- Varování není chyba: `HeaderSaved(fields, warning, reload)` ho
  posílá vedle `saved: true`, `document-autosave.js` ho vykreslí jako
  `alert alert-warning` do `[data-header-warnings]` (karta ho má nad
  hlavičkou) a malý stav v liště dál hlásí „Uloženo“. Bez JavaScriptu
  jde stejný text přes `TempData["HeaderWarning"]`, takže přímý POST
  na akci `Card` dopadne stejně.
- Záměna partnera ale mění i to, co `fields` nikdy neslal zpátky:
  přeceněné řádky (vlastní formulář, mimo hlavičku) a na sdílené
  kartě i plátce samotného (`Bill_to_Customer_No` v `HEADER_FIELDS`
  z `document-defaults.js` nikdy nebyl – jen jeho jméno). Proto
  `ApplyHeaderEditsAsync` vrací, zda se zákazník nebo plátce změnil,
  a `SaveHeader` v tom případě pošle `reload: true` místo (nebo vedle)
  `fields`: `document-autosave.js` pak celou kartu znovu načte
  (`window.location.reload()`), místo aby se snažil záplatovat
  hodnoty, na které nemá pole. Varování proto putuje i přes
  `TempData["HeaderWarning"]`, ne jen v JSON odpovědi, kterou reload
  stejně zahodí dřív, než ji kdokoli přečte.
- `applyServerFields` při zápisu hodnoty, kterou server změnil,
  pošle `input` i `change`. Titulek dokladu poslouchá na
  `[data-doc-party-name]`, takže bez těch událostí by po záměně
  zákazníka zůstal nad dokladem viset jeho předchůdce. Během zápisu
  je nastavené `applying`, aby si autosave vlastní události nespletl
  s psaním a neukládal podruhé.

## Výchozí hodnoty nového řádku
- Typ nového (prázdného) řádku určuje server, karta ho jen ukáže – 
  řádek přidaný bez JavaScriptu (přímý POST, import) tak vyjde 
  stejně. Nabídku typů i výchozí hodnotu nese view model 
  (`LineTypes`, `DefaultLineType`), `AddLine` prázdný `type` doplní 
  sám. 
- Pravidlo je v `Models/DocumentLineTypes.cs`: **Item** na dílovém 
  dokladu, **Model** na vozidlovém. 
- Vozidlový doklad nemá v hlavičce žádnou vlastní značku – 
  `VehiclePurchaseController` i `VehicleSalesController` zakládají 
  obyčejný nákupní / prodejní doklad a předávají ho stejné kartě. 
  Poznávacím znamením je řádek, který po sobě nechají, takže se 
  výchozí typ určuje z typů řádků dokladu. 
- Prodejní (a servisní) karta typ Model vůbec nemá – vozidlo se tam 
  prodává přes typ **Vehicle** (VIN, ne model z katalogu) – takže 
  vozidlový prodejní doklad zůstává na Item. 
- **Výchozí množství** jde stejnou cestou:
  `DocumentLineTypes.DefaultQuantityFor` vrací **1** pro řádek typu
  Item a nic pro ostatní typy (účet, model, vozidlo nemají co
  počítat). Karta to jen vykreslí (`DefaultQuantity` na view modelu),
  `AddLine` doplní stejnou hodnotu, když políčko dorazí prázdné.
  Doplňuje se jen do **prázdného** políčka, takže vlastní množství
  zůstane – i napsaná nula.
- **Řádek typu Item bez zboží** účtování odmítne hned,
  `DocumentLineTypes.MissingItemOn` → „Řádek N: Chybí zboží.“, a to
  ve výdeji, příjmu i na obou fakturačních cestách. Karta takový
  řádek nezaloží (lookup prázdné číslo odmítne), ale konverze nebo
  import ho přinést může, a dřív se o něj účtování zadrhlo až
  o kus dál – na chybějící skupině zboží nebo na dílu, který „nebyl
  nalezen“. Do součtů hlavičky nepřispívá: bez ceny jsou částky 0.

## Doplnění řádku z karty zboží
- Po výběru zboží doplní server (`IDocumentDefaultsService.ForLineAsync`,
  endpoint `Defaults/Item`) popis, **skupinu zboží**, DPH skupinu, MJ,
  lokaci a cenu. Skupina zboží na řádku (`Product_Group_Code`) je
  **otisk** pole „Skupina zboží“ z karty (`Item.Product_Group`);
  `Item_Category` je hrubší kategorie a na řádku není vůbec. Když
  karta skupinu nemá, zůstane políčko prázdné a vybere se ručně.
- Doplněná hodnota se do lookupu zapisuje přes `Field.fill`
  (`wwwroot/js/lookup.js`), ne jako by ji někdo psal. Dřív to šlo
  událostí `input`, což lookup bral jako rozepsané slovo: zapomněl,
  že hodnota je ověřená, zahodil popis a **znovu otevřel nabídku** –
  pole, které se právě správně vyplnilo, pak vypadalo, že čeká na
  potvrzení. `fill` hodnotu vloží potichu a nechá `validate()` jen
  dohledat název; `window.CardisLookup.fieldFor(input)` je cesta
  k lookupu daného políčka.
- Servisní karta má doplňování jen na serveru (vlastní
  `ResolveLineMasterDataAsync`): hodnota se uloží správně, ale
  nepředvyplní se na kartě – její řádek nemá `data-defaults="line"`.

## Master katalog a zakládání zboží z něj
Katalog výrobce se do vlastních tabulek nepřepisuje. `Item_Master`
je ten katalog tak, jak přišel – klíč `Make_Code` + `No_`, k tomu
`Item_Master_Price` (ceník podle `Item_Price_Category` a platnosti).
Skladové zboží (`Item`) z něj vzniká až ve chvíli, kdy ho někdo
opravdu potřebuje, a nese `Created_From_Master`.
- **`Item` je klíčované číslem samotným**, master značkou a číslem.
  Totéž číslo u dvou značek tedy dvakrát založit nejde a pokus
  skončí hláškou `Číslo N už existuje u značky X.` – číslo dílu je
  v tomhle skladu jednoznačné.
- **Co katalog neví**, doplní `Master_Default`: výchozí hodnota pole
  pro dvojici značka + typ záznamu (`Item` / `Model` / `Labor`).
  Prázdný `Make_Code` je odpověď pro všechny značky, řádek s vlastní
  značkou ji přebije – stejná konvence jako v cenotvorbě.
- **Typ zboží je vždy `Inventory`**, pokud nikdo neřekne jinak.
  Příjem i výdej účtují jen `Item_Type = 'Inventory'`, takže zboží
  bez typu nejde přijmout ani prodat – není to druh zboží, je to
  zboží, které nikdo nedodělal. Hodnota se proto hlídá na třech
  místech: `Master_Default` pro všechny značky (odtud ji bere
  zakládání z katalogu a hlásí ji jako použitou výchozí hodnotu),
  `DEFAULT` na sloupci `Item.Item_Type` (odtud každý `INSERT` mimo
  aplikaci) a `ItemTypes.OrDefault` v kódu (prázdný typ z karty nebo
  z katalogu, kterému někdo hodnotu vymazal). Fallback v
  `ItemFromMasterService` musí přijít **až po** `ApplyResolved` – ta
  zapisuje každé pole katalogu včetně těch bez výchozí hodnoty,
  takže počáteční hodnotu by přepsala na null.
- **Co katalog říká jinak**, přeloží `Master_Value_Convert`:
  výrobce píše `BMW-OEM`, tady je to `BMW`. `Source_Field` navíc
  dovolí hodnotu **odvodit z jiného pole** (kategorii ze skupiny
  dílů), takže se dá vyplnit i pole, o kterém katalog vůbec nemluví.
  Převod na prázdno je způsob, jak hodnotu z katalogu úmyslně
  zahodit a nechat rozhodnout výchozí hodnoty.
- **Pořadí, které rozhoduje** (`MasterDefaultsService.ResolveAsync`):
  převodník → hodnota z katalogu → výchozí hodnota značky → výchozí
  hodnota pro všechny značky. Kód, který dealer nemá ve svém
  číselníku, je na tom stejně jako prázdno – zahodí se, ale **řekne
  se to**, protože jinak by pole zůstalo tiše prázdné a našlo se za
  půl roku. Která pole to jsou a která jsou povinná, drží
  `MasterFieldCatalog` (u zboží `Product_Group`, `VAT_Group`
  a `Base_Unit_of_Measure`).
- **S prázdným povinným polem nevznikne nic** (`CanCreate`). Zboží
  bez skupiny zboží nejde zaúčtovat, takže by chyba přišla stejně –
  jen později a dál od toho, kdo ji umí spravit.
- **Dvě cesty k založení** (`IItemFromMasterService`): karta katalogu
  a **našeptávač na řádku dokladu** – číslo, které není skladovým
  zbožím, se dohledá v katalogu a založí rovnou (`LookupFields`
  → `ResolveTypedNumberAsync`). Je-li číslo v katalogu u víc značek,
  nezaloží se nic a uživatel si vybere (`Ambiguous`).
- **Ceny se počítají, nekopírují** (pravidla ze Setup → Cenotvorba).
  Díl, který výrobce neocenil, se založí **bez cen** a s varováním;
  odmítnout prodej kvůli chybějícímu ceníku by bylo horší. Varování
  nejsou chyby – použitá výchozí hodnota, zahozený kód z katalogu,
  chybějící ceník se vrací seznamem, aby uživatel věděl, co se
  dopočítalo za něj.
- **Souběh** řeší primární klíč: pomalejší ze dvou žádostí o totéž
  číslo spadne na `DbUpdateException`, řádek si načte znovu a vrátí
  ho jako úspěch – volající chtěl zboží, a to existuje.
- **Oprávnění:** `Master.ItemMaster.View` / `.Edit` (katalog),
  `Master.Item.View` / `.Edit` (karta zboží),
  `Item.CreateFromMaster` (zakládání – obě cesty),
  `Setup.MasterDefaults.View` / `.Edit` (Setup → Sklad → Výchozí
  hodnoty pro zakládání z master: výchozí hodnoty, převodník
  a náhled toho, co by z katalogu vzniklo).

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
- Vzorový CRUD pattern: `CustomersController` (Adresy, Zákazníci).
- **Sklad náhradních dílů už „plánovaný“ není** – stojí na něm
  příjem a výdej, rezervace, sešit požadavků a fakturace z příjemek;
  každé má svoji sekci výš. Kolečko **rezervace → sešit požadavků →
  nákupní objednávka** je uzavřené: slib z prodejní objednávky spadne
  do sešitu lokace, z něj vznikne objednávka a rezervace se po
  `Parent_Entry_No` dá dohledat zpátky. Co z něj chybí: sešit
  požadavků neumí návrh podle **minimálních zásob** (`Source` hodnotu
  `MinStock` zná, nic ji nezapisuje), a diagnostická stránka
  `Reservations` je pořád v Setupu, i když karta objednávky už
  rezervace obsluhuje sama.
- Plánováno: obchodní případy.

## Při přidávání nového modulu
Drž se stejného patternu jako u Customer: entita v Models/, DbContext 
DbSet, migrace, controller s async CRUD akcemi, ViewModel pokud view 
potřebuje jiná data než entita, Razor views ve stylu existujících.