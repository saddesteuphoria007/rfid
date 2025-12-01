using rfid_windows_app;
using System;
using System.Collections.Generic;
using System.Configuration;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace RfidBluetoothDemo
{
    public class ZohoHelper
    {
        private readonly string _clientId;
        private readonly string _clientSecret;
        private readonly string _redirectUri;
        private readonly string _refreshToken;
        private readonly string _apiBase;
        private readonly string _orgId;

        private string? _accessToken;

        private readonly HttpClient _http = new HttpClient();

        public event EventHandler<string>? Log;

        public ZohoHelper()
        {
            _clientId = ConfigurationManager.AppSettings["ZohoClientId"] ?? "";
            _clientSecret = ConfigurationManager.AppSettings["ZohoClientSecret"] ?? "";
            _redirectUri = ConfigurationManager.AppSettings["ZohoRedirectUri"] ?? "";
            _refreshToken = ConfigurationManager.AppSettings["ZohoRefreshToken"] ?? "";
            _apiBase = ConfigurationManager.AppSettings["ZohoApiBase"] ?? "https://www.zohoapis.com";
            _orgId = ConfigurationManager.AppSettings["ZohoOrgId"] ?? "";

            if (string.IsNullOrWhiteSpace(_orgId))
                throw new Exception("ZohoOrgId missing in App.config");
        }

        private void LogMsg(string msg) => Log?.Invoke(this, msg);

        // ================================
        //  REFRESH ACCESS TOKEN
        // ================================
        private async Task<bool> RefreshAccessTokenAsync()
        {
            LogMsg("Refreshing Zoho access token...");

            var tokenUrl =
                $"https://accounts.zoho.com/oauth/v2/token?" +
                $"refresh_token={_refreshToken}&client_id={_clientId}&client_secret={_clientSecret}&grant_type=refresh_token";

            var result = await _http.PostAsync(tokenUrl, null);
            var json = await result.Content.ReadAsStringAsync();

            LogMsg("Zoho token response: " + json);

            if (!result.IsSuccessStatusCode)
                return false;

            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("access_token", out var token))
                return false;

            _accessToken = token.GetString();
            return true;
        }

        // ================================
        //  GENERIC ZOHO API CALL
        // ================================
        private async Task<HttpResponseMessage> ZohoGetAsync(string url)
        {
            if (string.IsNullOrEmpty(_accessToken))
                await RefreshAccessTokenAsync();

            _http.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", _accessToken);

            var response = await _http.GetAsync(url);

            // If token expired, retry once
            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            {
                await RefreshAccessTokenAsync();
                _http.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", _accessToken);
                response = await _http.GetAsync(url);
            }

            return response;
        }

        private async Task<HttpResponseMessage> ZohoPostAsync(string url, object data)
        {
            if (string.IsNullOrEmpty(_accessToken))
                await RefreshAccessTokenAsync();

            _http.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Bearer", _accessToken);

            var jsonBody = JsonSerializer.Serialize(data);
            var content = new StringContent(jsonBody, Encoding.UTF8, "application/json");

            var response = await _http.PostAsync(url, content);

            // retry on token expiration
            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            {
                await RefreshAccessTokenAsync();
                _http.DefaultRequestHeaders.Authorization =
                    new AuthenticationHeaderValue("Bearer", _accessToken);
                response = await _http.PostAsync(url, content);
            }

            return response;
        }

        // ================================
        //  GET ITEM BY NAME (or EPC)
        // ================================
        public async Task<JsonDocument?> SearchItemAsync(string searchText)
        {
            string url =
                $"{_apiBase}/inventory/v1/items?organization_id={_orgId}&search_text={Uri.EscapeDataString(searchText)}";

            LogMsg("Searching item: " + searchText);

            var response = await ZohoGetAsync(url);
            var json = await response.Content.ReadAsStringAsync();

            LogMsg("SearchResponse: " + json);

            if (!response.IsSuccessStatusCode)
                return null;

            return JsonDocument.Parse(json);
        }

        // ================================
        //  CREATE NEW ITEM
        // ================================
        public async Task<bool> CreateItemAsync(string name, string sku)
        {
            var item = new
            {
                name = name,
                sku = sku,
                rate = 0,
                purchase_rate = 0,
                description = $"Auto-created from RFID tag {sku}"
            };

            string url =
                $"{_apiBase}/inventory/v1/items?organization_id={_orgId}";

            LogMsg("Creating item: " + sku);

            var result = await ZohoPostAsync(url, item);
            var json = await result.Content.ReadAsStringAsync();

            LogMsg("CreateResponse: " + json);

            return result.IsSuccessStatusCode;
        }

        // ================================
        //  CREATE ITEM ONLY IF NOT EXISTS
        // ================================
        public async Task<bool> CreateItemIfMissingAsync(string epc)
        {
            LogMsg("Checking if EPC exists: " + epc);

            var search = await SearchItemAsync(epc);

            if (search != null &&
                search.RootElement.TryGetProperty("items", out var arr) &&
                arr.GetArrayLength() > 0)
            {
                LogMsg("Item already exists.");
                return true;
            }

            LogMsg("Item does not exist — creating...");
            return await CreateItemAsync(epc, epc);
        }
    }
}
