using System.Net;
using Microsoft.AspNetCore.Mvc;
using CARDIS.Services;

namespace CARDIS.Controllers;

public class AresController : Controller
{
    private readonly AresService _aresService;

    public AresController(AresService aresService)
    {
        _aresService = aresService;
    }

    public async Task<IActionResult> Test()
    {
        var result = await _aresService.GetCompanyRawAsync("27074358");

        return Content(result, "text/plain");
    }

    [HttpGet]
    public async Task<IActionResult> Lookup(string ico)
    {
        if (string.IsNullOrWhiteSpace(ico))
        {
            return BadRequest(new { error = "Zadejte IČO." });
        }

        try
        {
            var subject = await _aresService.GetCompanyAsync(ico.Trim());

            if (subject == null)
            {
                return NotFound(new { error = "Subjekt s tímto IČO nebyl v ARES nalezen." });
            }

            var sidlo = subject.Sidlo;
            string? addressLine1 = null;

            if (sidlo != null)
            {
                var street = sidlo.NazevUlice ?? sidlo.NazevCastiObce ?? sidlo.NazevObce;
                addressLine1 = street;

                if (sidlo.CisloDomovni.HasValue)
                {
                    addressLine1 += " " + sidlo.CisloDomovni;

                    if (sidlo.CisloOrientacni.HasValue)
                    {
                        addressLine1 += "/" + sidlo.CisloOrientacni + sidlo.CisloOrientacniPismeno;
                    }
                }
            }

            return Json(new
            {
                name = subject.ObchodniJmeno,
                registeredName = subject.ObchodniJmeno,
                registrationNo = subject.Ico,
                vatRegistrationNo = subject.Dic,
                addressLine1,
                city = sidlo?.NazevObce,
                postCode = sidlo?.Psc?.ToString(),
                countryCode = "CZ",
                generalGroupCode = "TUZEMSKO",
                vatGroupCode = "21"
            });
        }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound)
        {
            return NotFound(new { error = "Subjekt s tímto IČO nebyl v ARES nalezen." });
        }
        catch (HttpRequestException)
        {
            return StatusCode(StatusCodes.Status502BadGateway, new { error = "Nepodařilo se spojit se službou ARES." });
        }
        catch (System.Text.Json.JsonException)
        {
            return StatusCode(StatusCodes.Status502BadGateway, new { error = "Neplatná odpověď ze služby ARES." });
        }
    }
}