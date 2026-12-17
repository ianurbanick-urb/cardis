using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CARDIS.Services;

/// <summary>What came back from ARES, as something the caller can act on.</summary>
public enum AresOutcome
{
    /// <summary>The register knows this IČO and the subject is in <c>Subject</c>.</summary>
    Found,

    /// <summary>The IČO is well formed and the register has no such subject.</summary>
    NotFound,

    /// <summary>Not eight digits, so there was nothing to ask about.</summary>
    InvalidIco,

    /// <summary>ARES could not be reached, or answered with a server error.</summary>
    Unavailable,

    /// <summary>ARES was reached but did not answer in time.</summary>
    Timeout,

    /// <summary>ARES answered with something that is not the JSON we know.</summary>
    BadResponse
}

/// <param name="Outcome">Which of the six things happened.</param>
/// <param name="Subject">The subject, only when <paramref name="Outcome"/> is Found.</param>
/// <param name="Ico">The IČO as it was asked for, normalized.</param>
/// <param name="Detail">What went wrong, for the log - never for the user.</param>
public sealed record AresResult(
    AresOutcome Outcome,
    AresSubjectDto? Subject,
    string? Ico,
    string? Detail);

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

    /// <summary>
    /// Digits only, padded to eight. An IČO is eight digits and people write it with
    /// spaces, with "CZ" in front, or without the leading zeros a short one has -
    /// "202070" is 00202070 and the register only answers to the long form.
    /// Returns null when nothing usable is left, or when there are more than eight
    /// digits: that is not a short IČO, it is a different number.
    /// </summary>
    public static string? NormalizeIco(string? ico)
    {
        if (string.IsNullOrWhiteSpace(ico))
        {
            return null;
        }

        var digits = new string(ico.Where(char.IsAsciiDigit).ToArray());

        if (digits.Length == 0 || digits.Length > 8)
        {
            return null;
        }

        return digits.PadLeft(8, '0');
    }

    /// <summary>
    /// Asks the register about one IČO. Nothing here throws for the ordinary endings -
    /// an unknown IČO, a register that is down or slow - because each of those is
    /// something different to tell the user, and an exception flattens them into one.
    /// </summary>
    public async Task<AresResult> GetCompanyAsync(string? ico, CancellationToken cancellationToken = default)
    {
        var normalized = NormalizeIco(ico);

        if (normalized == null)
        {
            return new AresResult(AresOutcome.InvalidIco, null, null, $"nelze normalizovat: '{ico}'");
        }

        // ARES REST API v3, ekonomické subjekty, one subject by IČO.
        var url = $"https://ares.gov.cz/ekonomicke-subjekty-v-be/rest/ekonomicke-subjekty/{normalized}";

        HttpResponseMessage response;
        string raw;

        try
        {
            response = await _httpClient.GetAsync(url, cancellationToken);
            raw = await response.Content.ReadAsStringAsync(cancellationToken);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            // HttpClient reports its own timeout as a cancellation nobody asked for.
            return new AresResult(AresOutcome.Timeout, null, normalized, ex.Message);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            return new AresResult(AresOutcome.Timeout, null, normalized, ex.Message);
        }
        catch (HttpRequestException ex)
        {
            return new AresResult(AresOutcome.Unavailable, null, normalized,
                $"{ex.HttpRequestError}: {ex.Message}");
        }

        if (response.StatusCode == HttpStatusCode.NotFound)
        {
            return new AresResult(AresOutcome.NotFound, null, normalized, Excerpt(raw));
        }

        if (!response.IsSuccessStatusCode)
        {
            return new AresResult(AresOutcome.Unavailable, null, normalized,
                $"HTTP {(int)response.StatusCode}: {Excerpt(raw)}");
        }

        AresSubjectDto? subject;

        try
        {
            subject = JsonSerializer.Deserialize<AresSubjectDto>(raw, SerializerOptions);
        }
        catch (JsonException ex)
        {
            return new AresResult(AresOutcome.BadResponse, null, normalized,
                $"{ex.Message} | {Excerpt(raw)}");
        }

        if (subject == null || string.IsNullOrWhiteSpace(subject.Ico))
        {
            // 200 with nothing in it: not a missing subject, a register answering oddly.
            return new AresResult(AresOutcome.BadResponse, null, normalized,
                $"prázdná odpověď | {Excerpt(raw)}");
        }

        return new AresResult(AresOutcome.Found, subject, normalized, null);
    }

    /// <summary>Enough of a body to recognise in the log, without pasting a page into it.</summary>
    private static string Excerpt(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return "(prázdné tělo)";
        }

        var flat = raw.Replace('\r', ' ').Replace('\n', ' ').Trim();

        return flat.Length <= 300 ? flat : flat[..300] + "…";
    }
}

public class AresSubjectDto
{
    public string? Ico { get; set; }
    public string? ObchodniJmeno { get; set; }
    public string? Dic { get; set; }

    /// <summary>Legal form as the register codes it ("112"), not as a name.</summary>
    public string? PravniForma { get; set; }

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
