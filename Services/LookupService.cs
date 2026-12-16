using CARDIS.Data;
using CARDIS.Models;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    /// <summary>A column the search window shows beyond code and description.</summary>
    /// <param name="Field">Which <see cref="LookupRow"/> property it reads: Extra or Extra2.</param>
    public record LookupColumn(string Field, string Title);

    /// <summary>Everything one lookup query needs: the data, who is asking, and what for.</summary>
    public class LookupQuery
    {
        public LookupQuery(
            CardisDbContext db, ICurrentUserService user, string term, string? filter,
            bool wideSearch = false)
        {
            Db = db;
            User = user;
            Term = term;
            Filter = filter;
            WideSearch = wideSearch;
        }

        public CardisDbContext Db { get; }
        public ICurrentUserService User { get; }

        /// <summary>What the user has typed, trimmed; empty when the window opens blank.</summary>
        public string Term { get; }

        public bool HasTerm => Term.Length > 0;

        /// <summary>
        /// True in the search window, false in the type-ahead. A catalogue of millions of
        /// rows is searched by number prefix while someone types - that is the one form
        /// that seeks an index - and by description only once they have opened the window
        /// and asked for it.
        /// </summary>
        public bool WideSearch { get; }

        /// <summary>
        /// Narrowing handed down by the page - a make, so only its models are offered.
        /// </summary>
        public string? Filter { get; }
    }

    /// <summary>
    /// One lookup table as the UI sees it. The query is written per entity rather than
    /// derived by reflection: each table reaches for its own extras (a part's stock, a
    /// customer's city) and only hand-written SQL keeps those to a single round trip.
    /// </summary>
    public class LookupDefinition
    {
        public required string Key { get; init; }

        /// <summary>Shown as the search window's heading.</summary>
        public required string Title { get; init; }

        public LookupMode Mode { get; init; } = LookupMode.Lookup;

        /// <summary>
        /// How much must be typed before suggesting. Short tables answer from one letter;
        /// the big ones would otherwise return a slice of the whole table on every keypress.
        /// </summary>
        public int MinChars { get; init; } = 1;

        public List<LookupColumn> Columns { get; init; } = new();

        public required Func<LookupQuery, IQueryable<LookupRow>> Query { get; init; }

        /// <summary>
        /// Rows offered below the table's own: records that exist somewhere else and would
        /// be created on being picked. Null for every lookup that has no such source.
        /// </summary>
        public Func<LookupQuery, IQueryable<LookupRow>>? CatalogueQuery { get; init; }

        /// <summary>How much must be typed before the second source is asked at all.</summary>
        public int CatalogueMinChars { get; init; } = 1;

        /// <summary>The heading those rows are listed under.</summary>
        public string? CatalogueLabel { get; init; }

        /// <summary>
        /// Where the browser posts to create one of them. Also what tells the browser that
        /// a number it cannot find might still be creatable.
        /// </summary>
        public string? CreateFromAction { get; init; }

        /// <summary>
        /// Where the search window sends someone who wants a record this table has not got
        /// yet - the customer card, opened blank. Unlike <see cref="CreateFromAction"/>,
        /// which creates a record from a second source without asking anything, this is a
        /// form the user fills in, so they leave the page they were on and come back.
        /// Null for the lookups whose records are not made by hand.
        /// </summary>
        public string? CreateUrl { get; init; }

        /// <summary>What that button says - "Nový zákazník".</summary>
        public string? CreateLabel { get; init; }

        /// <summary>
        /// The right it takes. Checked on the server when the window is filled and again
        /// by the card itself: hiding the button is a courtesy, the card decides.
        /// </summary>
        public string? CreatePermission { get; init; }
    }

    /// <summary>
    /// Collations the lookups reach for.
    ///
    /// CARDIS_test is Slovak_CI_AS: case already does not matter, accents do, so "Novak"
    /// finds nothing while "Novák" sits in the table. Comparing under the _AI form of the
    /// database's own collation relaxes exactly that one thing and leaves the sort order
    /// alone.
    /// </summary>
    public static class Collations
    {
        /// <summary>Case- and accent-insensitive, same culture as the database.</summary>
        public const string Loose = "Slovak_CI_AI";
    }

    /// <summary>
    /// The register of every code field in CARDIS and the one query behind all of them.
    /// </summary>
    public class LookupService
    {
        private readonly CardisDbContext _context;
        private readonly ICurrentUserService _currentUser;

        public LookupService(CardisDbContext context, ICurrentUserService currentUser)
        {
            _context = context;
            _currentUser = currentUser;
        }

        public const int DefaultSuggestionCount = 10;
        public const int ModalPageSize = 50;

        public static IReadOnlyList<LookupDefinition> Definitions { get; } = BuildDefinitions();

        private static readonly Dictionary<string, LookupDefinition> ByKey =
            Definitions.ToDictionary(d => d.Key, StringComparer.OrdinalIgnoreCase);

        public static LookupDefinition? Find(string? key) =>
            key != null && ByKey.TryGetValue(key, out var definition) ? definition : null;

        /// <summary>
        /// Suggestions or a page of the search window, ordered the way someone typing
        /// expects: what they typed exactly, then what starts with it, then the rest.
        /// </summary>
        public async Task<List<LookupRow>> SearchAsync(
            LookupDefinition definition, string? term, int skip, int take, string? filter)
        {
            var trimmed = (term ?? "").Trim();
            var query = definition.Query(new LookupQuery(_context, _currentUser, trimmed, filter));

            query = trimmed.Length == 0
                ? query.OrderBy(r => r.Code)
                : query
                    .OrderBy(r => r.Code == trimmed ? 0 : r.Code.StartsWith(trimmed) ? 1 : 2)
                    .ThenBy(r => r.Code);

            return await query.Skip(skip).Take(take).ToListAsync();
        }

        /// <summary>
        /// The second source's rows, already ordered by number. Kept apart from
        /// <see cref="SearchAsync"/> rather than unioned into it, because these rows go
        /// below the table's own and must never displace one of them.
        /// </summary>
        public async Task<List<LookupRow>> SearchCatalogueAsync(
            LookupDefinition definition, string? term, int take, string? filter, bool wideSearch)
        {
            var trimmed = (term ?? "").Trim();

            if (definition.CatalogueQuery == null || trimmed.Length < definition.CatalogueMinChars)
            {
                return new List<LookupRow>();
            }

            return await definition
                .CatalogueQuery(new LookupQuery(_context, _currentUser, trimmed, filter, wideSearch))
                .OrderBy(r => r.Code)
                .Take(take)
                .ToListAsync();
        }

        /// <summary>
        /// Every row, for a <see cref="LookupMode.Select"/> field rendered whole.
        /// </summary>
        public async Task<List<LookupRow>> AllAsync(LookupDefinition definition, string? filter = null)
        {
            return await definition
                .Query(new LookupQuery(_context, _currentUser, "", filter))
                .OrderBy(r => r.Code)
                .ToListAsync();
        }

        /// <summary>
        /// Checks a typed code and gives back the spelling the table stores, or null when
        /// the table does not know it. Blank is not an error - it resolves to null.
        /// </summary>
        public async Task<(bool IsKnown, string? Code)> ResolveAsync(
            string entityKey, string? typed, string? filter = null)
        {
            if (string.IsNullOrWhiteSpace(typed))
            {
                return (true, null);
            }

            var definition = Find(entityKey);

            if (definition == null)
            {
                throw new ArgumentException($"Lookup '{entityKey}' není registrován.", nameof(entityKey));
            }

            var trimmed = typed.Trim();

            // The database compares case-insensitively, so this both tests the code and
            // normalises it to how the table spells it.
            var code = await definition
                .Query(new LookupQuery(_context, _currentUser, trimmed, filter))
                .Where(r => r.Code == trimmed)
                .Select(r => r.Code)
                .FirstOrDefaultAsync();

            return (code != null, code);
        }

        /// <summary>The description beside a field that already holds a code.</summary>
        public async Task<string?> DescribeAsync(string entityKey, string? code, string? filter = null)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                return null;
            }

            var definition = Find(entityKey);

            if (definition == null)
            {
                return null;
            }

            var trimmed = code.Trim();

            return await definition
                .Query(new LookupQuery(_context, _currentUser, trimmed, filter))
                .Where(r => r.Code == trimmed)
                .Select(r => r.Description)
                .FirstOrDefaultAsync();
        }

        private static List<LookupDefinition> BuildDefinitions() => new()
        {
            new LookupDefinition
            {
                Key = "Customer",
                Title = "Zákazník",
                MinChars = 2,
                Columns =
                {
                    new LookupColumn("Extra", "Město"),
                    new LookupColumn("Extra2", "IČO")
                },
                CreateUrl = "/Customers/New",
                CreateLabel = "Nový zákazník",
                CreatePermission = Permissions.CustomersEdit,
                Query = q =>
                {
                    // A blocked customer is one nobody may sell to, so it is not offered.
                    var rows = q.Db.Customers.Where(c => c.Blocked != 1);

                    if (q.HasTerm)
                    {
                        // The two number fields keep their plain prefix comparison: a
                        // customer number and an IČO hold no accents, and a prefix is the
                        // one form of this search an index can answer. Only the name and
                        // the town, where accents live, pay for the looser collation - and
                        // those are a Contains, which scans either way.
                        rows = rows.Where(c =>
                            c.CustomerNo.StartsWith(q.Term)
                            || EF.Functions.Collate(c.Name, Collations.Loose).Contains(q.Term)
                            || (c.RegistrationNo != null && c.RegistrationNo.StartsWith(q.Term))
                            || q.Db.Addresses.Any(a => a.ID == c.AddressID
                                && a.City != null
                                && EF.Functions.Collate(a.City, Collations.Loose).Contains(q.Term)));
                    }

                    return rows.Select(c => new LookupRow
                    {
                        Code = c.CustomerNo,
                        Description = c.Name,
                        Extra = q.Db.Addresses
                            .Where(a => a.ID == c.AddressID)
                            .Select(a => a.City)
                            .FirstOrDefault(),
                        Extra2 = c.RegistrationNo
                    });
                }
            },

            new LookupDefinition
            {
                Key = "Vendor",
                Title = "Dodavatel",
                MinChars = 2,
                Columns =
                {
                    new LookupColumn("Extra", "Město"),
                    new LookupColumn("Extra2", "IČO")
                },
                CreateUrl = "/Vendors/New",
                CreateLabel = "Nový dodavatel",
                CreatePermission = Permissions.VendorsEdit,
                Query = q =>
                {
                    var rows = q.Db.Vendors.Where(v => v.Blocked != 1);

                    if (q.HasTerm)
                    {
                        rows = rows.Where(v =>
                            v.No_.StartsWith(q.Term)
                            || (v.Name != null
                                && EF.Functions.Collate(v.Name, Collations.Loose).Contains(q.Term))
                            || (v.RegistrationNo != null && v.RegistrationNo.StartsWith(q.Term))
                            || q.Db.Addresses.Any(a => a.ID == v.AddressID
                                && a.City != null
                                && EF.Functions.Collate(a.City, Collations.Loose).Contains(q.Term)));
                    }

                    return rows.Select(v => new LookupRow
                    {
                        Code = v.No_,
                        Description = v.Name,
                        Extra = q.Db.Addresses
                            .Where(a => a.ID == v.AddressID)
                            .Select(a => a.City)
                            .FirstOrDefault(),
                        Extra2 = v.RegistrationNo
                    });
                }
            },

            new LookupDefinition
            {
                Key = "Item",
                Title = "Zboží",
                MinChars = 2,
                Columns = { new LookupColumn("Extra", "Skupina"), new LookupColumn("Number", "Na skladě") },
                Query = q =>
                {
                    var locations = q.User.GetLocationCodes();
                    var rows = q.Db.Items.Where(i => i.Blocked != true);

                    if (q.HasTerm)
                    {
                        rows = rows.Where(i => i.Code.StartsWith(q.Term)
                            || (i.Description != null && i.Description.Contains(q.Term)));
                    }

                    return rows.Select(i => new LookupRow
                    {
                        Code = i.Code,
                        Description = i.Description,
                        Extra = i.Product_Group,
                        // What the person at this branch can actually reach for, not what
                        // the company owns somewhere else.
                        Number = q.Db.ItemLedgerEntries
                            .Where(e => e.Item_No == i.Code && locations.Contains(e.Location_Code))
                            .Sum(e => (decimal?)e.Quantity)
                    });
                },

                CatalogueLabel = "z katalogu, bude založeno",
                CreateFromAction = "/ItemFromMaster/Create",

                // Searching by description over a catalogue of millions of rows is not
                // something to do on every keystroke, so it waits for the search window
                // and for three characters.
                CatalogueMinChars = 1,

                CatalogueQuery = q =>
                {
                    // Creating an item is a right of its own. Without it the catalogue is
                    // not offered at all, so nobody is shown a row they cannot pick.
                    if (!q.User.HasPermission(Permissions.ItemCreateFromMaster))
                    {
                        return q.Db.ItemMasters.Where(m => false).Select(m => new LookupRow { Code = m.No_ });
                    }

                    var rows = q.Db.ItemMasters.Where(m => !m.Blocked);

                    if (!string.IsNullOrWhiteSpace(q.Filter))
                    {
                        rows = rows.Where(m => m.Make_Code == q.Filter);
                    }

                    // Prefix on No_ is the leading column of IX_Item_Master_No, so this
                    // seeks. The database collation is case-insensitive, so no casing work
                    // is done here - any would stop the index being used.
                    rows = q.WideSearch && q.Term.Length >= 3
                        ? rows.Where(m => m.No_.StartsWith(q.Term)
                            || (m.Search_Description != null && m.Search_Description.Contains(q.Term))
                            || (m.Description != null && m.Description.Contains(q.Term)))
                        : rows.Where(m => m.No_.StartsWith(q.Term));

                    // What this dealer already stocks is in the list above; offering it
                    // twice would invite creating what exists.
                    rows = rows.Where(m => !q.Db.Items.Any(i => i.Code == m.No_));

                    return rows.Select(m => new LookupRow
                    {
                        Code = m.No_,
                        Description = m.Description,
                        Extra = m.Make_Code,
                        Extra2 = m.Search_Description,
                        IsCatalogue = true
                    });
                }
            },

            new LookupDefinition
            {
                Key = "ItemMaster",
                Title = "Master zboží",
                MinChars = 2,
                Columns = { new LookupColumn("Extra", "Značka"), new LookupColumn("Extra2", "Hledací popis") },
                Query = q =>
                {
                    var rows = q.Db.ItemMasters.Where(m => !m.Blocked);

                    // A replaced or alternative number belongs to the same manufacturer, so
                    // the card hands down the make it is on and nothing else is offered.
                    if (!string.IsNullOrWhiteSpace(q.Filter))
                    {
                        rows = rows.Where(m => m.Make_Code == q.Filter);
                    }

                    if (q.HasTerm)
                    {
                        rows = rows.Where(m => m.No_.StartsWith(q.Term)
                            || (m.Description != null && m.Description.Contains(q.Term))
                            || (m.Search_Description != null && m.Search_Description.Contains(q.Term)));
                    }

                    return rows.Select(m => new LookupRow
                    {
                        Code = m.No_,
                        Description = m.Description,
                        Extra = m.Make_Code,
                        Extra2 = m.Search_Description
                    });
                }
            },

            new LookupDefinition
            {
                Key = "ItemPriceCategory",
                Title = "Cenová kategorie",
                Mode = LookupMode.Select,
                Query = q =>
                {
                    var rows = q.Db.ItemPriceCategories.AsQueryable();

                    if (q.HasTerm)
                    {
                        rows = rows.Where(c => c.Code.StartsWith(q.Term)
                            || (c.Description != null && c.Description.Contains(q.Term)));
                    }

                    return rows.Select(c => new LookupRow { Code = c.Code, Description = c.Description });
                }
            },

            new LookupDefinition
            {
                Key = "ItemCategory",
                Title = "Kategorie zboží",
                Mode = LookupMode.Select,
                Query = q =>
                {
                    var rows = q.Db.ItemCategories.AsQueryable();

                    if (q.HasTerm)
                    {
                        rows = rows.Where(c => c.Code.StartsWith(q.Term)
                            || (c.Description != null && c.Description.Contains(q.Term)));
                    }

                    return rows.Select(c => new LookupRow
                    {
                        Code = c.Code,
                        Description = c.Description
                    });
                }
            },

            new LookupDefinition
            {
                Key = "ItemGroup",
                Title = "Skupina dílů",
                Mode = LookupMode.Select,
                Columns = { new LookupColumn("Extra", "Značka") },
                Query = q =>
                {
                    var rows = q.Db.ItemGroups.AsQueryable();

                    // Group "B" means nothing without a make, so a card that knows its make
                    // hands it down and only that make's groups are offered.
                    if (!string.IsNullOrWhiteSpace(q.Filter))
                    {
                        rows = rows.Where(g => g.Make_Code == q.Filter);
                    }

                    if (q.HasTerm)
                    {
                        rows = rows.Where(g => g.Code.StartsWith(q.Term)
                            || (g.Description != null && g.Description.Contains(q.Term)));
                    }

                    return rows.Select(g => new LookupRow
                    {
                        Code = g.Code,
                        Description = g.Description,
                        Extra = g.Make_Code
                    });
                }
            },

            new LookupDefinition
            {
                Key = "ItemSalesPriceGroup",
                Title = "Skupina zákazníků pro ceny",
                Mode = LookupMode.Select,
                Query = q =>
                {
                    var rows = q.Db.ItemSalesPriceGroups.AsQueryable();

                    if (q.HasTerm)
                    {
                        rows = rows.Where(g => g.Code.StartsWith(q.Term)
                            || (g.Description != null && g.Description.Contains(q.Term)));
                    }

                    return rows.Select(g => new LookupRow { Code = g.Code, Description = g.Description });
                }
            },

            new LookupDefinition
            {
                Key = "PurchOrderType",
                Title = "Typ objednávky",
                Mode = LookupMode.Select,
                Query = q =>
                {
                    var rows = q.Db.PurchOrderTypes.AsQueryable();

                    if (q.HasTerm)
                    {
                        rows = rows.Where(t => t.Code.StartsWith(q.Term)
                            || (t.Description != null && t.Description.Contains(q.Term)));
                    }

                    return rows.Select(t => new LookupRow { Code = t.Code, Description = t.Description });
                }
            },

            new LookupDefinition
            {
                Key = "UnitOfMeasure",
                Title = "Měrná jednotka",
                Mode = LookupMode.Select,
                Query = q =>
                {
                    var rows = q.Db.UnitsOfMeasure.AsQueryable();

                    if (q.HasTerm)
                    {
                        rows = rows.Where(u => u.Code.StartsWith(q.Term)
                            || (u.Description != null && u.Description.Contains(q.Term)));
                    }

                    return rows.Select(u => new LookupRow { Code = u.Code, Description = u.Description });
                }
            },

            new LookupDefinition
            {
                Key = "Vehicle",
                Title = "Vozidlo",
                MinChars = 2,
                Columns = { new LookupColumn("Extra", "Značka a model"), new LookupColumn("Extra2", "SPZ") },
                Query = q =>
                {
                    var rows = q.Db.Vehicles.Where(v => v.Blocked != true);

                    if (q.HasTerm)
                    {
                        rows = rows.Where(v => v.VIN.StartsWith(q.Term)
                            || (v.Search_Description != null && v.Search_Description.Contains(q.Term))
                            || (v.License_No != null && v.License_No.Contains(q.Term)));
                    }

                    return rows.Select(v => new LookupRow
                    {
                        Code = v.VIN,
                        Description = v.Search_Description,
                        Extra = ((v.Make_Code ?? "") + " " + (v.Model_No ?? "")).Trim(),
                        Extra2 = v.License_No
                    });
                }
            },

            new LookupDefinition
            {
                Key = "Make",
                Title = "Značka",
                Query = q =>
                {
                    var rows = q.Db.Makes.AsQueryable();

                    if (q.HasTerm)
                    {
                        rows = rows.Where(m => m.Code.StartsWith(q.Term)
                            || (m.Description != null && m.Description.Contains(q.Term)));
                    }

                    return rows.Select(m => new LookupRow { Code = m.Code, Description = m.Description });
                }
            },

            new LookupDefinition
            {
                Key = "Model",
                Title = "Model",
                Columns = { new LookupColumn("Extra", "Značka") },
                Query = q =>
                {
                    var rows = q.Db.VehicleModels.AsQueryable();

                    // The page passes the make the user picked, so the models offered are
                    // only that make's.
                    if (!string.IsNullOrWhiteSpace(q.Filter))
                    {
                        rows = rows.Where(m => m.Make == q.Filter);
                    }

                    if (q.HasTerm)
                    {
                        rows = rows.Where(m => m.Code.StartsWith(q.Term)
                            || (m.Description != null && m.Description.Contains(q.Term)));
                    }

                    return rows.Select(m => new LookupRow
                    {
                        Code = m.Code,
                        Description = m.Description,
                        Extra = m.Make
                    });
                }
            },

            new LookupDefinition
            {
                Key = "Location",
                Title = "Lokace",
                Mode = LookupMode.Select,
                Query = q =>
                {
                    // Documents may only name a location the user works at.
                    var locations = q.User.GetLocationCodes();
                    var rows = q.Db.Locations.Where(l => locations.Contains(l.Code));

                    if (q.HasTerm)
                    {
                        rows = rows.Where(l => l.Code.StartsWith(q.Term) || l.Description.Contains(q.Term));
                    }

                    return rows.Select(l => new LookupRow { Code = l.Code, Description = l.Description });
                }
            },

            new LookupDefinition
            {
                Key = "ProductGroup",
                Title = "Skupina zboží",
                Query = q =>
                {
                    var rows = q.Db.ProductGroups.AsQueryable();

                    if (q.HasTerm)
                    {
                        rows = rows.Where(g => g.Code.StartsWith(q.Term)
                            || (g.Description != null && g.Description.Contains(q.Term)));
                    }

                    return rows.Select(g => new LookupRow { Code = g.Code, Description = g.Description });
                }
            },

            new LookupDefinition
            {
                Key = "GeneralGroup",
                Title = "Obecná skupina",
                Mode = LookupMode.Select,
                Query = q =>
                {
                    var rows = q.Db.GeneralGroups.AsQueryable();

                    if (q.HasTerm)
                    {
                        rows = rows.Where(g => g.Code.StartsWith(q.Term)
                            || (g.Description != null && g.Description.Contains(q.Term)));
                    }

                    return rows.Select(g => new LookupRow { Code = g.Code, Description = g.Description });
                }
            },

            new LookupDefinition
            {
                Key = "VatGroup",
                Title = "Skupina DPH",
                Mode = LookupMode.Select,
                Query = q =>
                {
                    var rows = q.Db.VatGroups.AsQueryable();

                    if (q.HasTerm)
                    {
                        rows = rows.Where(g => g.Code.StartsWith(q.Term)
                            || (g.Description != null && g.Description.Contains(q.Term)));
                    }

                    return rows.Select(g => new LookupRow { Code = g.Code, Description = g.Description });
                }
            },

            new LookupDefinition
            {
                Key = "CustomerPostingGroup",
                Title = "Účto skupina zákazníka",
                Mode = LookupMode.Select,
                Query = q =>
                {
                    var rows = q.Db.CustomerPostingGroups.AsQueryable();

                    if (q.HasTerm)
                    {
                        rows = rows.Where(g => g.Code.StartsWith(q.Term)
                            || (g.Description != null && g.Description.Contains(q.Term)));
                    }

                    return rows.Select(g => new LookupRow { Code = g.Code, Description = g.Description });
                }
            },

            new LookupDefinition
            {
                Key = "VendorPostingGroup",
                Title = "Účto skupina dodavatele",
                Mode = LookupMode.Select,
                Query = q =>
                {
                    var rows = q.Db.VendorPostingGroups.AsQueryable();

                    if (q.HasTerm)
                    {
                        rows = rows.Where(g => g.Code.StartsWith(q.Term)
                            || (g.Description != null && g.Description.Contains(q.Term)));
                    }

                    return rows.Select(g => new LookupRow { Code = g.Code, Description = g.Description });
                }
            },

            new LookupDefinition
            {
                Key = "Account",
                Title = "Konto",
                MinChars = 2,
                Columns = { new LookupColumn("Extra", "Třída") },
                Query = q =>
                {
                    var rows = q.Db.ChartOfAccounts.AsQueryable();

                    if (q.HasTerm)
                    {
                        rows = rows.Where(a => a.Account_No.StartsWith(q.Term)
                            || a.Description.Contains(q.Term));
                    }

                    return rows.Select(a => new LookupRow
                    {
                        Code = a.Account_No,
                        Description = a.Description,
                        Extra = a.Account_Class
                    });
                }
            },

            new LookupDefinition
            {
                Key = "PaymentTerm",
                Title = "Platební podmínka",
                Mode = LookupMode.Select,
                Query = q =>
                {
                    var rows = q.Db.PaymentTerms.AsQueryable();

                    if (q.HasTerm)
                    {
                        rows = rows.Where(t => t.Code.StartsWith(q.Term)
                            || (t.Description != null && t.Description.Contains(q.Term)));
                    }

                    return rows.Select(t => new LookupRow { Code = t.Code, Description = t.Description });
                }
            },

            new LookupDefinition
            {
                Key = "PaymentMethod",
                Title = "Způsob platby",
                Mode = LookupMode.Select,
                Query = q =>
                {
                    var rows = q.Db.PaymentMethods.AsQueryable();

                    if (q.HasTerm)
                    {
                        rows = rows.Where(m => m.Code.StartsWith(q.Term)
                            || (m.Description != null && m.Description.Contains(q.Term)));
                    }

                    return rows.Select(m => new LookupRow { Code = m.Code, Description = m.Description });
                }
            },

            new LookupDefinition
            {
                Key = "Labor",
                Title = "Práce",
                Query = q =>
                {
                    var rows = q.Db.Labors.AsQueryable();

                    if (q.HasTerm)
                    {
                        rows = rows.Where(l => l.Code.StartsWith(q.Term)
                            || (l.Description != null && l.Description.Contains(q.Term)));
                    }

                    return rows.Select(l => new LookupRow { Code = l.Code, Description = l.Description });
                }
            },

            new LookupDefinition
            {
                Key = "Salesperson",
                Title = "Prodejce",
                Query = q =>
                {
                    var rows = q.Db.Salespersons.AsQueryable();

                    if (q.HasTerm)
                    {
                        rows = rows.Where(s => s.Code.StartsWith(q.Term)
                            || (s.Description != null && s.Description.Contains(q.Term)));
                    }

                    return rows.Select(s => new LookupRow { Code = s.Code, Description = s.Description });
                }
            },

            new LookupDefinition
            {
                Key = "Country",
                Title = "Země",
                Query = q =>
                {
                    var rows = q.Db.Countries.AsQueryable();

                    if (q.HasTerm)
                    {
                        rows = rows.Where(c => c.Code.StartsWith(q.Term)
                            || (c.Description != null && c.Description.Contains(q.Term)));
                    }

                    return rows.Select(c => new LookupRow { Code = c.Code, Description = c.Description });
                }
            },

            new LookupDefinition
            {
                Key = "Language",
                Title = "Jazyk",
                Mode = LookupMode.Select,
                Query = q =>
                {
                    var rows = q.Db.Languages.AsQueryable();

                    if (q.HasTerm)
                    {
                        rows = rows.Where(l => l.Code.StartsWith(q.Term)
                            || (l.Description != null && l.Description.Contains(q.Term)));
                    }

                    return rows.Select(l => new LookupRow { Code = l.Code, Description = l.Description });
                }
            },

            new LookupDefinition
            {
                Key = "Title",
                Title = "Oslovení",
                Mode = LookupMode.Select,
                Query = q =>
                {
                    var rows = q.Db.Titles.AsQueryable();

                    if (q.HasTerm)
                    {
                        rows = rows.Where(t => t.Code.StartsWith(q.Term)
                            || (t.Description != null && t.Description.Contains(q.Term)));
                    }

                    return rows.Select(t => new LookupRow { Code = t.Code, Description = t.Description });
                }
            },

            new LookupDefinition
            {
                Key = "CustomerType",
                Title = "Typ zákazníka",
                Mode = LookupMode.Select,
                Query = q =>
                {
                    var rows = q.Db.CustomerTypes.AsQueryable();

                    if (q.HasTerm)
                    {
                        rows = rows.Where(t => t.Code.StartsWith(q.Term)
                            || (t.Description != null && t.Description.Contains(q.Term)));
                    }

                    return rows.Select(t => new LookupRow { Code = t.Code, Description = t.Description });
                }
            },

            new LookupDefinition
            {
                Key = "PostCode",
                Title = "PSČ",
                MinChars = 2,
                Columns = { new LookupColumn("Extra", "Země") },
                Query = q =>
                {
                    var rows = q.Db.PostCodes.AsQueryable();

                    if (q.HasTerm)
                    {
                        rows = rows.Where(p => p.Code.StartsWith(q.Term)
                            || (p.City != null && p.City.Contains(q.Term)));
                    }

                    return rows.Select(p => new LookupRow
                    {
                        Code = p.Code,
                        Description = p.City,
                        Extra = p.CountryCode
                    });
                }
            },

            new LookupDefinition
            {
                Key = "NumberSeries",
                Title = "Číselná řada",
                // A handful per location: short enough to show whole in the setup grid.
                Mode = LookupMode.Select,
                Query = q =>
                {
                    var rows = q.Db.NumberSeries.AsQueryable();

                    if (q.HasTerm)
                    {
                        rows = rows.Where(s => s.Code.StartsWith(q.Term)
                            || (s.Description != null && s.Description.Contains(q.Term)));
                    }

                    return rows.Select(s => new LookupRow { Code = s.Code, Description = s.Description });
                }
            }
        };
    }
}
