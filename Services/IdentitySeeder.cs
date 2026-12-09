using CARDIS.Data;
using CARDIS.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace CARDIS.Services
{
    /// <summary>
    /// Creates the first administrator on a database that has no users yet, so a fresh
    /// installation can be signed into. The login and the password come from configuration
    /// (Seed:AdminLogin, Seed:AdminPassword - user secrets in development), never from the
    /// code; only the hash Identity makes of the password is stored.
    ///
    /// With users already present, or without the configuration, the seeder does nothing.
    /// </summary>
    public static class IdentitySeeder
    {
        public const string AdminRoleCode = "ADMIN";

        public static async Task SeedAdministratorAsync(IServiceProvider services, IConfiguration configuration, ILogger logger)
        {
            using var scope = services.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<CardisDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

            if (await context.Users.AnyAsync())
            {
                return;
            }

            var login = configuration["Seed:AdminLogin"];
            var password = configuration["Seed:AdminPassword"];

            if (string.IsNullOrWhiteSpace(login) || string.IsNullOrWhiteSpace(password))
            {
                logger.LogWarning(
                    "Databáze nemá žádného uživatele a Seed:AdminLogin/Seed:AdminPassword nejsou nastavené - " +
                    "administrátor nebyl založen. Nastav je v user secrets a aplikaci spusť znovu.");
                return;
            }

            // The test branch is simply the branch the first location belongs to - a new
            // installation has one, and the administrator has to be able to work somewhere.
            var location = await context.Locations
                .OrderBy(l => l.Code)
                .FirstOrDefaultAsync();

            var user = new ApplicationUser
            {
                UserName = login,
                Email = configuration["Seed:AdminEmail"],
                EmailConfirmed = true,
                Full_Name = "Administrátor",
                Branch_ID = location?.BranchID,
                Is_Active = true,
                Must_Change_Password = false,
                LockoutEnabled = true
            };

            var created = await userManager.CreateAsync(user, password);

            if (!created.Succeeded)
            {
                logger.LogError("Administrátora se nepodařilo založit: {Errors}",
                    string.Join("; ", created.Errors.Select(e => e.Description)));
                return;
            }

            context.UserRoles.Add(new UserRole { User_Id = user.Id, Role_Code = AdminRoleCode });

            if (location is not null)
            {
                context.UserLocations.Add(new UserLocation
                {
                    User_Id = user.Id,
                    Location_Code = location.Code,
                    Is_Default = true
                });
            }

            context.AuditLog.Add(new AuditLogEntry
            {
                Timestamp = DateTime.Now,
                User_Name = "(seed)",
                Entity = AuditLogService.EntityUser,
                Entity_Key = login,
                Action = "Created",
                Details = "První administrátor založený z konfigurace při startu aplikace."
            });

            await context.SaveChangesAsync();

            logger.LogInformation("Založen administrátor {Login}.", login);
        }
    }
}
