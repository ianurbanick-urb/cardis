using System.Text.Json;
using System.Text.Json.Serialization;

namespace CARDIS.Services;

public class AresService
{
    private readonly HttpClient _httpClient;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public AresService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<string> GetCompanyRawAsync(string ico)
    {
        var url = $"https://ares.gov.cz/ekonomicke-subjekty-v-be/rest/ekonomicke-subjekty/{ico}";

        return await _httpClient.GetStringAsync(url);
    }

    public async Task<AresSubjectDto?> GetCompanyAsync(string ico)
    {
        var raw = await GetCompanyRawAsync(ico);

        return JsonSerializer.Deserialize<AresSubjectDto>(raw, SerializerOptions);
    }
}

public class AresSubjectDto
{
    public string? Ico { get; set; }
    public string? ObchodniJmeno { get; set; }
    public string? Dic { get; set; }
    public AresAddressDto? Sidlo { get; set; }
}

public class AresAddressDto
{
    public string? NazevStatu { get; set; }
    public string? KodStatu { get; set; }
    public string? NazevObce { get; set; }
    public string? NazevCastiObce { get; set; }
    public string? NazevUlice { get; set; }
    public int? CisloDomovni { get; set; }
    public int? CisloOrientacni { get; set; }
    public string? CisloOrientacniPismeno { get; set; }
    public int? Psc { get; set; }
    public string? TextovaAdresa { get; set; }
}