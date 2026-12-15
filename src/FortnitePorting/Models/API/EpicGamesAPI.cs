using System.Threading.Tasks;
using FortnitePorting.Application;
using FortnitePorting.Exporting;
using FortnitePorting.Models.API.Base;
using FortnitePorting.Models.API.Responses;
using RestSharp;

namespace FortnitePorting.Models.API;

public class EpicGamesAPI(RestClient client) : APIBase(client)
{
    private const string OATH_VERIFY_URL = "https://account-public-service-prod.ol.epicgames.com/account/api/oauth/verify";

    public async Task VerifyAuthAsync()
    {
        var auth = await ExecuteAsync<EpicAuthResponse>(OATH_VERIFY_URL, parameters:
        [
            new HeaderParameter("Authorization", $"bearer {AppSettings.Application.EpicAuth?.Token}")
        ]);

        if (auth is null)
        {
            AppSettings.Application.EpicAuth = await ApiClient.EpicAuthTokenAsync();
        }
    }
}