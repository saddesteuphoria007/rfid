using System;
using System.Configuration;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace rfid_windows_app
{
    public static class ZohoAuth
    {
        private static readonly string ClientId = ConfigurationManager.AppSettings["ZohoClientId"];
        private static readonly string ClientSecret = ConfigurationManager.AppSettings["ZohoClientSecret"];
        private static readonly string RefreshToken = ConfigurationManager.AppSettings["ZohoRefreshToken"];

        private static string _accessToken = "";
        private static DateTime _accessTokenExpiry = DateTime.MinValue;

        /// <summary>
        /// Returns a valid access token. Refreshes automatically if expired.
        /// </summary>
        public static async Task<string> GetAccessTokenAsync()
        {
            // If we still have a valid token, return it
            if (DateTime.UtcNow < _accessTokenExpiry && !string.IsNullOrEmpty(_accessToken))
                return _accessToken;

            // Otherwise, refresh using refresh_token
            using var client = new HttpClient();

            var url =
                $"https://accounts.zoho.com/oauth/v2/token" +
                $"?refresh_token={RefreshToken}" +
                $"&client_id={ClientId}" +
                $"&client_secret={ClientSecret}" +
                $"&grant_type=refresh_token";

            var response = await client.PostAsync(url, null);
            var json = JObject.Parse(await response.Content.ReadAsStringAsync());

            if (json["access_token"] == null)
                throw new Exception("Could not refresh access token: \n" + json.ToString());

            // Store new access token
            _accessToken = json["access_token"]!.ToString();
            _accessTokenExpiry = DateTime.UtcNow.AddHours(1);

            return _accessToken;
        }
    }
}
