using FortnitePorting.Models.API.Responses;
using Newtonsoft.Json;
using Serilog;

namespace FortnitePorting.Exporting;

public static class ApiClient
{
    public const string FORTNITE_PORTING_URL = "https://api.fortniteporting.app/v2";
    private const string EPIC_TOKEN_URL = "https://account-public-service-prod03.ol.epicgames.com/account/api/oauth/token";
    private const string EPIC_BASIC_TOKEN = "basic ZWM2ODRiOGM2ODdmNDc5ZmFkZWEzY2IyYWQ4M2Y1YzY6ZTFmMzFjMjExZjI4NDEzMTg2MjYyZDM3YTEzZmM4NGQ=";

    private static readonly HttpClient Client = new() { DefaultRequestHeaders = { { "User-Agent", "FortnitePorting" } } };

    public static async Task<FortniteVersionResponse?> FortniteVersionAsync(string version = "latest")
        => await SendAsync<FortniteVersionResponse>(new HttpRequestMessage(HttpMethod.Get, $"{FORTNITE_PORTING_URL}/fortnite/versions/{version}"));

    public static async Task<EpicAuthResponse?> EpicAuthTokenAsync()
    {
        var request = new HttpRequestMessage(HttpMethod.Post, EPIC_TOKEN_URL)
        {
            Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("grant_type", "client_credentials")])
        };
        request.Headers.TryAddWithoutValidation("Authorization", EPIC_BASIC_TOKEN);
        return await SendAsync<EpicAuthResponse>(request);
    }

    public static async Task<FileInfo?> DownloadFileAsync(string url, string destination)
    {
        Log.Information("Downloading {url} to {destination}", url, destination);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);

        var partialFile = new FileInfo($"{destination}.part");
        try
        {
            await using (var stream = await Client.GetStreamAsync(url))
            await using (var output = partialFile.Create())
                await stream.CopyToAsync(output);

            partialFile.MoveTo(destination, overwrite: true);
            return new FileInfo(destination);
        }
        catch (Exception e) when (e is HttpRequestException or IOException or TaskCanceledException)
        {
            Log.Warning("Failed to download {url} to {destination}: {message}", url, destination, e.Message);
            partialFile.Delete();
            return null;
        }
    }

    private static async Task<T?> SendAsync<T>(HttpRequestMessage request)
    {
        using (request)
        {
            try
            {
                using var response = await Client.SendAsync(request);
                Log.Information("[{Method}] {StatusCode}: {Uri}", request.Method, (int) response.StatusCode, request.RequestUri);
                return response.IsSuccessStatusCode ? JsonConvert.DeserializeObject<T>(await response.Content.ReadAsStringAsync()) : default;
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
            {
                Log.Warning("Failed to reach {Uri}: {message}", request.RequestUri, e.Message);
                return default;
            }
        }
    }
}
