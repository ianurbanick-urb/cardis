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
}