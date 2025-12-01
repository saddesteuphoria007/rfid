using System;
using System.Collections.Generic;
using System.Configuration;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace RfidBluetoothDemo
{
    public static class ZohoWrapper
    {
        private static readonly HttpClient httpClient = new HttpClient();

        // Temporary starting access token (optional) - will be refreshed automatically.
        // You can remove this after refresh flow has been validated.
        private static string accessToken = "1000.672253b70428ca17cc05f1e05d449634.81a8877961e22035cdc17349aa7eab95";

        // YOUR refresh token (long-lived) - obtained earlier
        private static readonly string refreshToken = "1000.f676daf5f1b731f3fdf1f0a8092dc953.18cb748d31f125f148939903bb2e076f";

        // load client id / secret / org from App.config (recommended)
        private static readonly string clientId = ConfigurationManager.AppSettings["ZohoClientId"];
        private static readonly string clientSecret = ConfigurationManager.AppSettings["ZohoClientSecret"];
        private static readonly string orgId = ConfigurationManager.AppSettings["ZohoOrgId"];

        // API domain from token response
        private static string apiDomain = "https://www.zohoapis.com"; // default; overridden if needed

        private static bool isRefreshing = false;
        private static readonly object refreshLock = new object();

        private static async Task RefreshAccessTokenAsync()
        {
            // avoid concurrent refreshes
            lock (refreshLock)
            {
                if (isRefreshing) return;
                isRefreshing = true;
            }

            try
            {
                if (string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
                    throw new InvalidOperationException("ZohoClientId or ZohoClientSecret missing in AppSettings.");

                var data = new Dictionary<string, string>
                {
                    { "refresh_token", refreshToken },
                    { "client_id", clientId! },
                    { "client_secret", clientSecret! },
                    { "grant_type", "refresh_token" }
                };

                using var content = new FormUrlEncodedContent(data);

                // Use accounts.zoho.com (US domain) — change if your token uses another DC.
                var resp = await httpClient.PostAsync("https://accounts.zoho.com/oauth/v2/token", content);
                var respText = await resp.Content.ReadAsStringAsync();
                var json = JObject.Parse(respText);

                if (json["access_token"] == null)
                    throw new Exception("Failed to refresh access token: " + respText);

                accessToken = json["access_token"]!.ToString();
                if (json["api_domain"] != null)
                    apiDomain = json["api_domain"]!.ToString();
            }
            finally
            {
                isRefreshing = false;
            }
        }

        private static async Task<HttpResponseMessage> SendWithAutoRefresh(Func<Task<HttpResponseMessage>> requestFunc)
        {
            var response = await requestFunc();
            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            {
                await RefreshAccessTokenAsync();
                response = await requestFunc();
            }
            return response;
        }

        public static async Task<JObject> GetItemsAsync()
        {
            if (string.IsNullOrWhiteSpace(orgId))
                throw new InvalidOperationException("ZohoOrgId missing in AppSettings.");

            httpClient.DefaultRequestHeaders.Clear();
            httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Zoho-oauthtoken", accessToken);

            var url = $"{apiDomain}/inventory/v1/items?organization_id={orgId}";
            // NOTE: some Zoho Inventory endpoints differ by API version; if v1 fails, use /api/v1/items. Use what works for your account.
            var response = await SendWithAutoRefresh(() => httpClient.GetAsync(url));
            var text = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
                throw new Exception($"Error fetching items: {response.StatusCode} - {text}");

            return JObject.Parse(text);
        }

        public static async Task<bool> CreateItemAsync(string name, string sku, int quantity)
        {
            if (string.IsNullOrWhiteSpace(orgId))
                throw new InvalidOperationException("ZohoOrgId missing in AppSettings.");

            httpClient.DefaultRequestHeaders.Clear();
            httpClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Zoho-oauthtoken", accessToken);

            // Build the payload according to Zoho Inventory API. Using the common "items" create format.
            var payload = new JObject
            {
                ["name"] = name,
                ["sku"] = sku,
                ["rate"] = 0,
                ["initial_stock"] = quantity,
                ["initial_stock_rate"] = 0
            };

            var url = $"{apiDomain}/inventory/v1/items?organization_id={orgId}";
            var content = new StringContent(payload.ToString(), Encoding.UTF8, "application/json");

            var response = await SendWithAutoRefresh(() => httpClient.PostAsync(url, content));
            var respText = await response.Content.ReadAsStringAsync();

            if (!response.IsSuccessStatusCode)
                throw new Exception($"Error creating item: {response.StatusCode} - {respText}");

            return true;
        }
    }
}
