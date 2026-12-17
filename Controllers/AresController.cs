using Microsoft.AspNetCore.Mvc;
using CARDIS.Services;

namespace CARDIS.Controllers;

public class AresController : Controller
{
    private readonly AresService _aresService;
    private readonly ILogger<AresController> _logger;

    public AresController(AresService aresService, ILogger<AresController> logger)
    {
        _aresService = aresService;
        _logger = logger;
    }

    [HttpGet]
    public async Task<IActionResult> Lookup(string? ico, CancellationToken cancellationToken)
    {
        AresResult result;

        try
        {
            result = await _aresService.GetCompanyAsync(ico, cancellationToken);
        }
        catch (Exception ex)
        {
            // Nothing below this line may reach the error page. The card reads the answer
            // as JSON, so an HTML page is a parse failure on the other side and the user
            // is told "nepodařilo se načíst" about a register that was never the problem.
            _logger.LogError(ex, "ARES: dotaz na IČO {Ico} skončil neošetřenou výjimkou.", ico);

            return StatusCode(StatusCodes.Status502BadGateway,
                new { error = "Při dotazu do ARES došlo k chybě. Zkuste to prosím znovu." });
        }

        switch (result.Outcome)
        {
            case AresOutcome.InvalidIco:
                return BadRequest(new { error = "IČO musí mít 1 až 8 číslic." });

            case AresOutcome.NotFound:
                _logger.LogInformation("ARES: IČO {Ico} není v registru. {Detail}", result.Ico, result.Detail);

                return NotFound(new { error = $"IČO {result.Ico} není v registru ARES." });

            case AresOutcome.Timeout:
                _logger.LogWarning("ARES: dotaz na IČO {Ico} vypršel. {Detail}", result.Ico, result.Detail);

                return StatusCode(StatusCodes.Status504GatewayTimeout,
                    new { error = "ARES neodpovídá. Zkuste to prosím za chvíli." });

            case AresOutcome.Unavailable:
                _logger.LogWarning("ARES: dotaz na IČO {Ico} selhal. {Detail}", result.Ico, result.Detail);

                return StatusCode(StatusCodes.Status502BadGateway,
                    new { error = "Službu ARES se nepodařilo zastihnout. Zkuste to prosím za chvíli." });

            case AresOutcome.BadResponse:
                _logger.LogError("ARES: odpověď na IČO {Ico} nešla přečíst. {Detail}", result.Ico, result.Detail);

                return StatusCode(StatusCodes.Status502BadGateway,
                    new { error = "ARES vrátil odpověď, které CARDIS nerozumí." });
        }

        var subject = result.Subject!;
        var sidlo = subject.Sidlo;

        return Json(new
        {
            name = subject.ObchodniJmeno,
            registeredName = subject.ObchodniJmeno,
            registrationNo = subject.Ico,
            vatRegistrationNo = subject.Dic,
            addressLine1 = StreetLine(sidlo),
            city = sidlo?.NazevObce,
            postCode = sidlo?.Psc?.ToString(),
            countryCode = sidlo?.KodStatu ?? "CZ",
            generalGroupCode = "TUZEMSKO",
            vatGroupCode = "21"
        });
    }

    /// <summary>
    /// "Sedláčkova 191/9" out of the register's separate pieces. A seat with no street
    /// name falls back to the part of town and then the town itself, which is how the
    /// register writes an address in a village that has no street names.
    /// </summary>
    private static string? StreetLine(AresAddressDto? sidlo)
    {
        if (sidlo == null)
        {
            return null;
        }

        var line = sidlo.NazevUlice ?? sidlo.NazevCastiObce ?? sidlo.NazevObce;

        if (sidlo.CisloDomovni.HasValue)
        {
            line += " " + sidlo.CisloDomovni;

            if (sidlo.CisloOrientacni.HasValue)
            {
                line += "/" + sidlo.CisloOrientacni + sidlo.CisloOrientacniPismeno;
            }
        }

        return string.IsNullOrWhiteSpace(line) ? null : line.Trim();
    }
}
