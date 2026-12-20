using IRI.Maptor.Core.Common.Helpers;
using IRI.Maptor.Core.Common.Contracts.Google;
using System.Net;
using System.Net.Http;
using System.Text;
using IRI.Maptor.Core.Common.Services;

namespace IRI.Maptor.Core.Security.Services.Google
{
    public static class GoogleOAuthService
    {

        const string _clientID = "xxxx.apps.googleusercontent.com";
        const string _clientSecret = "xxxx";


        const string authorizationEndpoint = "https://accounts.google.com/o/oauth2/v2/auth";
        const string tokenEndpoint = "https://www.googleapis.com/oauth2/v4/token";
        const string userInfoEndpoint = "https://www.googleapis.com/oauth2/v3/userinfo";

        const string userinfoRequestURI = "https://www.googleapis.com/oauth2/v3/userinfo";
        const string tokenRequestURI = "https://www.googleapis.com/oauth2/v4/token";

        private static readonly HttpClient _http = new HttpClient();

        public static async Task<Response<GoogleOAuthUserInfoResult>> RunOAuth2()
        {
            // Generates state and PKCE values.
            string state = CryptographyHelper.GetRandomDataBase64url(32);

            string code_verifier = CryptographyHelper.GetRandomDataBase64url(32);

            string code_challenge = CryptographyHelper.GetBase64urlEncodeNoPadding(HashAlgorithmHelper.GetSha256(code_verifier));

            const string code_challenge_method = "S256";

            // Creates a redirect URI using an available port on the loopback address.
            string redirectURI = string.Format("http://{0}:{1}/", IPAddress.Loopback, NetworkUtilities.GetRandomUnusedPort());
            //output("redirect URI: " + redirectURI);

            // Creates an HttpListener to listen for requests on that redirect URI.
            var http = new HttpListener();
            http.Prefixes.Add(redirectURI);
            //output("Listening..");
            http.Start();

            // Creates the OAuth 2.0 authorization request.
            string authorizationRequest = string.Format("{0}?response_type=code&scope=email%20openid%20profile&redirect_uri={1}&client_id={2}&state={3}&code_challenge={4}&code_challenge_method={5}",
                authorizationEndpoint,
                System.Uri.EscapeDataString(redirectURI),
                _clientID,
                state,
                code_challenge,
                code_challenge_method);

            // Opens request in the browser.
            System.Diagnostics.Process.Start(authorizationRequest);

            // Waits for the OAuth authorization response.
            var context = await http.GetContextAsync();

            // Brings this app back to the foreground.
            //this.Activate();

            // Sends an HTTP response to the browser.
            var response = context.Response;
            string responseString = string.Format("<html><head><meta http-equiv='refresh' content='10;url=https://google.com'></head><body>Please return to the app.</body></html>");
            var buffer = System.Text.Encoding.UTF8.GetBytes(responseString);
            response.ContentLength64 = buffer.Length;
            var responseOutput = response.OutputStream;
            Task responseTask = responseOutput.WriteAsync(buffer, 0, buffer.Length).ContinueWith((task) =>
            {
                responseOutput.Close();
                http.Stop();
                //Console.WriteLine("HTTP server stopped.");
            });

            // Checks for errors.
            if (context.Request.QueryString.Get("error") != null)
            {
                //output(String.Format("OAuth authorization error: {0}.", context.Request.QueryString.Get("error")));
                return ResponseFactory.CreateError<GoogleOAuthUserInfoResult>($"OAuth authorization error: {context.Request.QueryString.Get("error")}.");
            }
            if (context.Request.QueryString.Get("code") == null
                || context.Request.QueryString.Get("state") == null)
            {
                //output("Malformed authorization response. " + context.Request.QueryString);
                return ResponseFactory.CreateError<GoogleOAuthUserInfoResult>("Malformed authorization response. " + context.Request.QueryString);
            }

            // extracts the code
            var code = context.Request.QueryString.Get("code");
            var incoming_state = context.Request.QueryString.Get("state");

            // Compares the received state to the expected value, to ensure that
            // this app made the request which resulted in authorization.
            if (incoming_state != state)
            {
                //output(String.Format("Received request with invalid state ({0})", incoming_state));
                return ResponseFactory.CreateError<GoogleOAuthUserInfoResult>($"Received request with invalid state ({incoming_state})");
            }
            //output("Authorization code: " + code);

            // Starts the code exchange at the Token Endpoint.
            return await PerformCodeExchange(code, code_verifier, redirectURI);
        }

        private static async Task<Response<GoogleOAuthUserInfoResult>> PerformCodeExchange(string code, string code_verifier, string redirectURI)
        {
            //("Exchanging code for tokens...");

            // builds the  request
            //string tokenRequestURI = "https://www.googleapis.com/oauth2/v4/token";
            string tokenRequestBody = string.Format("code={0}&redirect_uri={1}&client_id={2}&code_verifier={3}&client_secret={4}&scope=&grant_type=authorization_code",
                code,
                System.Uri.EscapeDataString(redirectURI),
                _clientID,
                code_verifier,
                _clientSecret
                );

            // sends the request
            using var content = new StringContent(tokenRequestBody, Encoding.ASCII, "application/x-www-form-urlencoded");

            try
            {
                using var tokenResponse = await _http.PostAsync(tokenRequestURI, content);

                string responseText = await tokenResponse.Content.ReadAsStringAsync();

                if (!tokenResponse.IsSuccessStatusCode)
                    return ResponseFactory.CreateError<GoogleOAuthUserInfoResult>(responseText);

                // converts to dictionary
                Dictionary<string, string> tokenEndpointDecoded = JsonHelper.Deserialize<Dictionary<string, string>>(responseText);

                string access_token = tokenEndpointDecoded["access_token"];

                return await GetUserInfo(access_token);
            }
            catch (HttpRequestException)
            {
                return ResponseFactory.CreateError<GoogleOAuthUserInfoResult>(string.Empty);
            }
        }
         
        private static async Task<Response<GoogleOAuthUserInfoResult>> GetUserInfo(string access_token)
        {
            //("Making API Call to Userinfo...");

            // builds the  request

            // sends the request
            using var request = new HttpRequestMessage(HttpMethod.Get, userinfoRequestURI);

            request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {access_token}");

            // gets the response
            using var userinfoResponse = await _http.SendAsync(request);

            string resultString = await userinfoResponse.Content.ReadAsStringAsync();

            try
            {
                return ResponseFactory.Create(JsonHelper.Deserialize<GoogleOAuthUserInfoResult>(resultString));
            }
            catch (Exception ex)
            {
                return ResponseFactory.CreateError<GoogleOAuthUserInfoResult>(ex.Message);
            }

        }

    }
}
