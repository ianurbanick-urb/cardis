using System.Text.Json;

namespace CARDIS.Services;

public class AresService
{
    private readonly HttpClient _httpClient;

    public AresService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<string> GetCompanyRawAsync(string ico)
    {
        var url = $"https://ares.gov.cz/ekonomicke-subjekty-v-be/rest/ekonomicke-subjekty/{ico}";

        return await _httpClient.GetStringAsync(url);
    }
}