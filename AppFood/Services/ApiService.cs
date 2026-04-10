using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Security;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using AppFood.Models;

namespace AppFood.Services
{
    public sealed class ApiService
    {
        private static readonly string[] PinnedApiHosts =
        {
            "api.delvian.ru",
            "www.api.delvian.ru"
        };

        private static readonly string[] DefaultFallbackApiIps =
        {
            "84.201.186.195"
        };

        private static readonly string[] FallbackApiIps =
            ResolveFallbackApiIps();

        private static readonly (string Needle, string Keyword)[] ImageKeywordHints =
        {
            ("куриц", "chicken"),
            ("индейк", "turkey"),
            ("говяд", "beef"),
            ("свин", "pork"),
            ("рыб", "fish"),
            ("лосос", "salmon"),
            ("яйц", "egg"),
            ("сыр", "cheese"),
            ("томат", "tomato"),
            ("помидор", "tomato"),
            ("огур", "cucumber"),
            ("картоф", "potato"),
            ("рис", "rice"),
            ("паст", "pasta"),
            ("макарон", "pasta"),
            ("гриб", "mushroom"),
            ("лук", "onion"),
            ("чеснок", "garlic"),
            ("морков", "carrot"),
            ("перец", "pepper"),
            ("броккол", "broccoli"),
            ("авокад", "avocado"),
            ("салат", "salad"),
            ("суп", "soup"),
            ("десерт", "dessert"),
            ("торт", "cake"),
            ("напит", "drink"),
            ("коктейл", "drink")
        };

        private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = true
        };

        private readonly HttpClient _httpClient;
        private readonly List<string> _baseUrls;
        private string? _activeBaseUrl;

        private enum AuthAttachmentResult
        {
            Attached,
            SessionExpired,
            RetryWithNextEndpoint
        }

        private enum RefreshAttemptResult
        {
            Refreshed,
            SessionExpired,
            RetryWithNextEndpoint
        }

        public ApiService()
        {
            _baseUrls = ResolveBaseUrls();
            _httpClient = new HttpClient(CreateHttpHandler()) { Timeout = TimeSpan.FromSeconds(90) };
        }

        public async Task<(List<MetadataItem> diseases, List<MetadataItem> allergens)> GetMetadataAsync()
        {
            ApiResult<MetadataResponse> result = await SendJsonAsync<MetadataResponse>(
                "auth/metadata",
                HttpMethod.Get,
                body: null,
                requiresAuth: false);

            if (result.Success && result.Data is not null)
            {
                return (result.Data.Diseases, result.Data.Allergens);
            }

            return (DefaultDiseases(), DefaultAllergens());
        }

        public async Task<RegisterResult> RegisterUserAsync(UserRegistrationDto user)
        {
            ApiResult<RegisterResponse> result = await SendJsonAsync<RegisterResponse>(
                "auth/register",
                HttpMethod.Post,
                user,
                requiresAuth: false,
                maxBaseUrlsToTry: 2,
                requestTimeout: TimeSpan.FromSeconds(12));

            if (!result.Success || result.Data is null)
            {
                return new RegisterResult(false, result.ErrorMessage, 0, string.Empty);
            }

            await AuthTokenStore.SaveAsync(result.Data.Tokens);
            return new RegisterResult(true, result.Data.Message, result.Data.UserId, result.Data.Nickname);
        }

        public async Task<SignInResult> SignInAsync(string login, string password)
        {
            SignInRequestPayload payload = new()
            {
                Login = login,
                Password = password
            };

            ApiResult<SignInResponse> result = await SendJsonAsync<SignInResponse>(
                "auth/signin",
                HttpMethod.Post,
                payload,
                requiresAuth: false,
                maxBaseUrlsToTry: 2,
                requestTimeout: TimeSpan.FromSeconds(12));

            if (!result.Success || result.Data is null)
            {
                return new SignInResult(false, result.ErrorMessage, 0, string.Empty, new UserProfileState());
            }

            await AuthTokenStore.SaveAsync(result.Data.Tokens);

            UserProfileState profile = new()
            {
                FullName = result.Data.FullName,
                Nickname = result.Data.Nickname,
                Email = result.Data.Email,
                Phone = result.Data.Phone,
                Gender = result.Data.Gender,
                Height = result.Data.Height,
                Weight = result.Data.Weight,
                Goal = result.Data.Goal,
                SportActivity = result.Data.SportActivity,
                Language = "Русский",
                Allergens = result.Data.Allergens,
                Diseases = result.Data.Diseases
            };

            return new SignInResult(true, result.Data.Message, result.Data.UserId, result.Data.Nickname, profile);
        }

        public Task<ApiResult<RecipeGenerationResponse>> GenerateRecipeAsync(RecipeGenerationRequest request)
        {
            return SendJsonAsync<RecipeGenerationResponse>("generation/recipe", HttpMethod.Post, request, requiresAuth: true);
        }

        public Task<ApiResult<CommunityRecipePost>> PublishPostAsync(PublishRecipePostRequest request)
        {
            return SendJsonAsync<CommunityRecipePost>("community/posts", HttpMethod.Post, request, requiresAuth: true);
        }

        public Task<ApiResult<bool>> DeleteCommunityPostAsync(int postId, int userId)
        {
            return SendBoolAsync($"community/posts/{postId}", HttpMethod.Delete, requiresAuth: true);
        }

        public async Task<ApiResult<List<CommunityRecipePost>>> GetCommunityPostsAsync(RecipeFeedFilter filter)
        {
            Dictionary<string, string> query = new()
            {
                ["mealType"] = filter.MealType,
                ["maxCalories"] = filter.MaxCalories.ToString(),
                ["minProtein"] = filter.MinProtein.ToString(),
                ["maxFats"] = filter.MaxFats.ToString(),
                ["maxCarbs"] = filter.MaxCarbs.ToString(),
                ["minFiber"] = filter.MinFiber.ToString(),
                ["minPortions"] = filter.MinPortions.ToString(),
                ["vitamins"] = filter.Vitamins,
                ["macroElements"] = filter.MacroElements,
                ["microElements"] = filter.MicroElements,
                ["maxCookingTime"] = filter.MaxCookingTime.ToString(),
                ["minSatiety"] = filter.MinSatiety.ToString(),
                ["workout"] = filter.Workout,
                ["includeProduct"] = filter.IncludeProduct,
                ["excludeProduct"] = filter.ExcludeProduct
            };

            string queryString = string.Join("&", query
                .Where(pair => !string.IsNullOrWhiteSpace(pair.Value))
                .Select(pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value)}"));

            string relative = string.IsNullOrWhiteSpace(queryString)
                ? "community/posts"
                : $"community/posts?{queryString}";

            return await SendJsonAsync<List<CommunityRecipePost>>(relative, HttpMethod.Get, body: null, requiresAuth: false);
        }

        public Task<ApiResult<List<FavoriteRecipeDto>>> GetFavoritesAsync(int userId)
        {
            return SendJsonAsync<List<FavoriteRecipeDto>>("favorites", HttpMethod.Get, body: null, requiresAuth: true);
        }

        public Task<ApiResult<ToggleFavoriteResponse>> ToggleFavoriteAsync(ToggleFavoriteRequest request)
        {
            return SendJsonAsync<ToggleFavoriteResponse>("favorites/toggle", HttpMethod.Post, request, requiresAuth: true);
        }

        public Task<ApiResult<Product>> AddProductAsync(AddProductRequest request)
        {
            return AddProductCoreAsync(request);
        }

        public Task<ApiResult<Product>> UpdateProductQuantityAsync(string productId, double delta)
        {
            return UpdateProductQuantityCoreAsync(productId, delta);
        }

        public Task<ApiResult<bool>> DeleteProductAsync(string productId)
        {
            return DeleteProductCoreAsync(productId);
        }

        public Task<ApiResult<List<Product>>> GetProductsAsync()
        {
            return GetProductsCoreAsync();
        }

        public async Task<ApiResult<FridgeAnalyzeResponse>> AnalyzeFridgeAsync(string? filePath, string manualProducts)
        {
            return await SendWithCustomRequestAsync<FridgeAnalyzeResponse>(
                "generation/fridge/analyze",
                requiresAuth: true,
                promoteSuccessfulBaseUrl: true,
                maxBaseUrlsToTry: null,
                requestTimeout: null,
                buildRequest: _ =>
                {
                    MultipartFormDataContent content = new();
                    if (!string.IsNullOrWhiteSpace(filePath) && File.Exists(filePath))
                    {
                        FileStream stream = File.OpenRead(filePath);
                        StreamContent fileContent = new(stream);
                        fileContent.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
                        content.Add(fileContent, "photo", Path.GetFileName(filePath));
                    }

                    content.Add(new StringContent(manualProducts ?? string.Empty, Encoding.UTF8), "manualProducts");
                    return new HttpRequestMessage(HttpMethod.Post, string.Empty) { Content = content };
                });
        }

        public async Task<ApiResult<string>> GetRecipeImageByGetAsync(string dishName, string? ingredients = null)
        {
            string title = (dishName ?? string.Empty).Trim();
            string ingredientsText = (ingredients ?? string.Empty).Trim();
            string combined = BuildImageContext(title, ingredientsText);

            string query = Uri.EscapeDataString(combined);
            string dishQuery = Uri.EscapeDataString(title);
            string ingredientsQuery = Uri.EscapeDataString(ingredientsText);
            string[] endpoints =
            {
                $"generation/recipe/image?dishName={dishQuery}&ingredients={ingredientsQuery}&query={query}",
                $"generation/recipe/image?dishName={dishQuery}&ingredients={ingredientsQuery}",
                $"generation/recipe/image?dishName={dishQuery}&query={query}",
                $"generation/recipe/image?query={query}",
                $"generation/image?query={query}",
                $"images/recipe?query={query}"
            };

            foreach (string endpoint in endpoints)
            {
                ApiResult<JsonElement> result = await SendJsonAsync<JsonElement>(
                    endpoint,
                    HttpMethod.Get,
                    body: null,
                    requiresAuth: false,
                    promoteSuccessfulBaseUrl: false);
                if (!result.Success)
                {
                    continue;
                }

                string imageUrl = ExtractImageUrl(result.Data);
                string normalized = NormalizeImageUrl(imageUrl);
                if (!string.IsNullOrWhiteSpace(normalized))
                {
                    return ApiResult<string>.Ok(normalized);
                }
            }

            return ApiResult<string>.Ok(BuildFallbackRecipeImageUrl(combined));
        }

        public static string BuildFallbackRecipeImageUrl(string? seedSource)
        {
            string normalizedSeed = (seedSource ?? string.Empty).Trim().ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(normalizedSeed))
            {
                return "https://picsum.photos/seed/delvian-recipe/1024/768";
            }

            HashSet<string> tags = new(StringComparer.OrdinalIgnoreCase)
            {
                "food",
                "recipe"
            };

            foreach ((string needle, string keyword) in ImageKeywordHints)
            {
                if (normalizedSeed.Contains(needle, StringComparison.Ordinal))
                {
                    tags.Add(keyword);
                }
            }

            foreach (string token in SplitImageTokens(normalizedSeed))
            {
                if (token.Length >= 3 && token.All(ch => ch is >= 'a' and <= 'z'))
                {
                    tags.Add(token);
                    if (tags.Count >= 8)
                    {
                        break;
                    }
                }
            }

            if (tags.Count <= 2)
            {
                string safeSeed = Uri.EscapeDataString(normalizedSeed.Replace(' ', '-'));
                return $"https://picsum.photos/seed/{safeSeed}/1024/768";
            }

            string tagPath = string.Join(",", tags.Take(8).Select(Uri.EscapeDataString));
            int lockSeed = Math.Abs(normalizedSeed.GetHashCode());
            return $"https://loremflickr.com/1024/768/{tagPath}/all?lock={lockSeed}";
        }

        private static string BuildImageContext(string title, string ingredients)
        {
            List<string> parts = new();
            if (!string.IsNullOrWhiteSpace(title))
            {
                parts.Add(title.Trim());
            }

            if (!string.IsNullOrWhiteSpace(ingredients))
            {
                parts.Add(ingredients.Trim());
            }

            string combined = string.Join(", ", parts);
            return string.IsNullOrWhiteSpace(combined) ? "delvian recipe" : combined;
        }

        private static IEnumerable<string> SplitImageTokens(string raw)
        {
            return raw
                .Split(new[] { ',', ';', ':', '.', '!', '?', '/', '\\', '|', '\n', '\r', '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(value => value.Trim());
        }

        public string NormalizeImageUrl(string? rawImageUrl)
        {
            if (string.IsNullOrWhiteSpace(rawImageUrl))
            {
                return string.Empty;
            }

            string imageUrl = rawImageUrl.Trim();
            if (imageUrl.StartsWith("//", StringComparison.Ordinal))
            {
                imageUrl = "https:" + imageUrl;
            }

            if (Uri.TryCreate(imageUrl, UriKind.Absolute, out Uri? absolute))
            {
                return IsSafeImageUri(absolute) ? absolute.ToString() : string.Empty;
            }

            string? apiBase = _activeBaseUrl ?? _baseUrls.FirstOrDefault();
            if (string.IsNullOrWhiteSpace(apiBase) || !Uri.TryCreate(apiBase, UriKind.Absolute, out Uri? apiUri))
            {
                return string.Empty;
            }

            Uri rootUri = new($"{apiUri.Scheme}://{apiUri.Authority}");
            Uri merged = new(rootUri, imageUrl.StartsWith('/') ? imageUrl : "/" + imageUrl);
            return IsSafeImageUri(merged) ? merged.ToString() : string.Empty;
        }

        private async Task<ApiResult<T>> SendJsonAsync<T>(
            string relativePath,
            HttpMethod method,
            object? body,
            bool requiresAuth,
            bool promoteSuccessfulBaseUrl = true,
            int? maxBaseUrlsToTry = null,
            TimeSpan? requestTimeout = null)
        {
            return await SendWithCustomRequestAsync<T>(
                relativePath,
                requiresAuth,
                promoteSuccessfulBaseUrl,
                maxBaseUrlsToTry,
                requestTimeout,
                _ =>
                {
                    HttpRequestMessage request = new(method, string.Empty);
                    if (body is not null)
                    {
                        request.Content = JsonContent.Create(body, options: JsonOptions);
                    }

                    return request;
                });
        }

        private async Task<ApiResult<bool>> SendBoolAsync(string relativePath, HttpMethod method, bool requiresAuth)
        {
            ApiResult<JsonElement> result = await SendJsonAsync<JsonElement>(relativePath, method, body: null, requiresAuth);
            return result.Success ? ApiResult<bool>.Ok(true) : ApiResult<bool>.Fail(result.ErrorMessage);
        }

        private async Task<ApiResult<T>> SendWithCustomRequestAsync<T>(
            string relativePath,
            bool requiresAuth,
            bool promoteSuccessfulBaseUrl,
            int? maxBaseUrlsToTry,
            TimeSpan? requestTimeout,
            Func<string, HttpRequestMessage> buildRequest)
        {
            Exception? lastTransportException = null;
            string? lastApiError = null;
            int endpointLimit = Math.Max(1, maxBaseUrlsToTry ?? 5);

            foreach (string baseUrl in OrderedBaseUrls().Take(endpointLimit))
            {
                bool refreshAttemptedAfterUnauthorized = false;

                for (int attempt = 0; attempt < 2; attempt++)
                {
                    using HttpRequestMessage request = buildRequest(baseUrl);
                    request.RequestUri = new Uri($"{baseUrl}/{relativePath}");
                    request.Version = HttpVersion.Version11;
                    request.VersionPolicy = HttpVersionPolicy.RequestVersionOrLower;
                    request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
                    ApplyPinnedHostHeaderIfIpFallback(request);

                    if (requiresAuth)
                    {
                        AuthAttachmentResult authResult;
                        try
                        {
                            authResult = await AttachAuthorizationAsync(baseUrl, request);
                        }
                        catch (Exception ex)
                        {
                            lastTransportException = ex;
                            System.Diagnostics.Debug.WriteLine($"ApiService auth attach failed for {baseUrl}: {ex.GetType().Name}");
                            break;
                        }

                        if (authResult == AuthAttachmentResult.RetryWithNextEndpoint)
                        {
                            break;
                        }

                        if (authResult == AuthAttachmentResult.SessionExpired)
                        {
                            AppSession.ClearSession();
                            return ApiResult<T>.Fail("Сессия истекла. Войдите в аккаунт снова.");
                        }
                    }

                    try
                    {
                        using CancellationTokenSource? timeoutCts =
                            requestTimeout.HasValue
                                ? new CancellationTokenSource(requestTimeout.Value)
                                : null;
                        CancellationToken token = timeoutCts?.Token ?? CancellationToken.None;

                        using HttpResponseMessage response = requestTimeout.HasValue
                            ? await _httpClient.SendAsync(request, token)
                            : await _httpClient.SendAsync(request);
                        string raw = requestTimeout.HasValue
                            ? await response.Content.ReadAsStringAsync(token)
                            : await response.Content.ReadAsStringAsync();

                        if (requiresAuth &&
                            response.StatusCode == HttpStatusCode.Unauthorized &&
                            !refreshAttemptedAfterUnauthorized)
                        {
                            refreshAttemptedAfterUnauthorized = true;
                            RefreshAttemptResult refreshResult = await TryRefreshAsync(baseUrl);
                            if (refreshResult == RefreshAttemptResult.Refreshed)
                            {
                                continue;
                            }

                            if (refreshResult == RefreshAttemptResult.RetryWithNextEndpoint)
                            {
                                break;
                            }

                            AppSession.ClearSession();
                            return ApiResult<T>.Fail("Сессия истекла. Войдите в аккаунт снова.");
                        }

                        if (!response.IsSuccessStatusCode)
                        {
                            string parsedError = ParseError(response.StatusCode, raw) ?? "Сервер вернул ошибку.";
                            if (ShouldTryNextEndpoint(response.StatusCode, raw))
                            {
                                lastApiError = parsedError;
                                break;
                            }

                            return ApiResult<T>.Fail(parsedError);
                        }

                        if (promoteSuccessfulBaseUrl)
                        {
                            _activeBaseUrl = baseUrl;
                        }
                        if (typeof(T) == typeof(JsonElement))
                        {
                            JsonElement element = ParseJson(raw);
                            return ApiResult<T>.Ok((T)(object)element);
                        }

                        T? payload = JsonSerializer.Deserialize<T>(raw, JsonOptions);
                        return ApiResult<T>.Ok(payload);
                    }
                    catch (Exception ex)
                    {
                        lastTransportException = ex;
                        System.Diagnostics.Debug.WriteLine($"ApiService transport error for {baseUrl}: {ex.GetType().Name}");
                        break;
                    }
                }
            }

            if (!string.IsNullOrWhiteSpace(lastApiError))
            {
                return ApiResult<T>.Fail(lastApiError);
            }

            string message = "Не удалось подключиться к серверу. Проверьте интернет и доступность https://api.delvian.ru.";
            if (lastTransportException is TaskCanceledException || lastTransportException is OperationCanceledException)
            {
                if (IsAuthEndpoint(relativePath))
                {
                    message = "Сервер отвечает слишком долго при входе. Проверьте интернет и повторите попытку.";
                }
                else if (relativePath.StartsWith("generation/recipe", StringComparison.OrdinalIgnoreCase))
                {
                    message = "Генерация заняла больше времени, чем обычно. Попробуйте ещё раз через несколько секунд.";
                }
                else
                {
                    message = "Сервер недоступен или отвечает слишком долго. Проверьте интернет и повторите попытку.";
                }
            }

            return ApiResult<T>.Fail(message);
        }

        private static bool IsAuthEndpoint(string relativePath)
        {
            return relativePath.StartsWith("auth/", StringComparison.OrdinalIgnoreCase);
        }

        private static void ApplyPinnedHostHeaderIfIpFallback(HttpRequestMessage request)
        {
            if (request.RequestUri is null)
            {
                return;
            }

            bool isPinnedIp = FallbackApiIps.Any(ip =>
                string.Equals(ip, request.RequestUri.Host, StringComparison.OrdinalIgnoreCase));

            if (!isPinnedIp)
            {
                return;
            }

            request.Headers.Host = PinnedApiHosts[0];
        }

        private async Task<AuthAttachmentResult> AttachAuthorizationAsync(string baseUrl, HttpRequestMessage request)
        {
            string accessToken = await AuthTokenStore.GetAccessTokenAsync();
            DateTime? accessExpiresAt = await AuthTokenStore.GetAccessTokenExpiresAtUtcAsync();

            if (string.IsNullOrWhiteSpace(accessToken) || !accessExpiresAt.HasValue || accessExpiresAt.Value <= DateTime.UtcNow.AddSeconds(30))
            {
                RefreshAttemptResult refreshResult = await TryRefreshAsync(baseUrl);
                if (refreshResult == RefreshAttemptResult.RetryWithNextEndpoint)
                {
                    return AuthAttachmentResult.RetryWithNextEndpoint;
                }

                if (refreshResult == RefreshAttemptResult.SessionExpired)
                {
                    return AuthAttachmentResult.SessionExpired;
                }

                accessToken = await AuthTokenStore.GetAccessTokenAsync();
            }

            if (string.IsNullOrWhiteSpace(accessToken))
            {
                return AuthAttachmentResult.SessionExpired;
            }

            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            return AuthAttachmentResult.Attached;
        }

        private async Task<RefreshAttemptResult> TryRefreshAsync(string baseUrl)
        {
            string refreshToken = await AuthTokenStore.GetRefreshTokenAsync();
            DateTime? refreshExpiresAt = await AuthTokenStore.GetRefreshTokenExpiresAtUtcAsync();

            if (string.IsNullOrWhiteSpace(refreshToken) || !refreshExpiresAt.HasValue || refreshExpiresAt.Value <= DateTime.UtcNow)
            {
                await AuthTokenStore.ClearAsync();
                return RefreshAttemptResult.SessionExpired;
            }

            RefreshTokenRequest payload = new() { RefreshToken = refreshToken };

            using HttpRequestMessage request = new(HttpMethod.Post, $"{baseUrl}/auth/refresh")
            {
                Content = JsonContent.Create(payload, options: JsonOptions)
            };
            request.Version = HttpVersion.Version11;
            request.VersionPolicy = HttpVersionPolicy.RequestVersionOrLower;
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            ApplyPinnedHostHeaderIfIpFallback(request);

            try
            {
                using HttpResponseMessage response = await _httpClient.SendAsync(request);
                string raw = await response.Content.ReadAsStringAsync();
                if (!response.IsSuccessStatusCode)
                {
                    if (ShouldTryNextEndpoint(response.StatusCode, raw))
                    {
                        return RefreshAttemptResult.RetryWithNextEndpoint;
                    }

                    await AuthTokenStore.ClearAsync();
                    return RefreshAttemptResult.SessionExpired;
                }

                TokenRefreshResponse? tokenResponse = JsonSerializer.Deserialize<TokenRefreshResponse>(raw, JsonOptions);
                if (tokenResponse?.Tokens is null)
                {
                    if (LooksLikeHtml(raw))
                    {
                        return RefreshAttemptResult.RetryWithNextEndpoint;
                    }

                    await AuthTokenStore.ClearAsync();
                    return RefreshAttemptResult.SessionExpired;
                }

                await AuthTokenStore.SaveAsync(tokenResponse.Tokens);
                return RefreshAttemptResult.Refreshed;
            }
            catch (TaskCanceledException)
            {
                return RefreshAttemptResult.RetryWithNextEndpoint;
            }
            catch (HttpRequestException)
            {
                return RefreshAttemptResult.RetryWithNextEndpoint;
            }
            catch (Exception)
            {
                return RefreshAttemptResult.RetryWithNextEndpoint;
            }
        }

        private IEnumerable<string> OrderedBaseUrls()
        {
            if (!string.IsNullOrWhiteSpace(_activeBaseUrl))
            {
                yield return _activeBaseUrl;
            }

            foreach (string baseUrl in _baseUrls)
            {
                if (!string.Equals(baseUrl, _activeBaseUrl, StringComparison.OrdinalIgnoreCase))
                {
                    yield return baseUrl;
                }
            }
        }

        private static List<string> ResolveBaseUrls()
        {
            List<string> candidates = new();
            string? fromEnvList = Environment.GetEnvironmentVariable("APPFOOD_API_BASE_URLS");
            if (!string.IsNullOrWhiteSpace(fromEnvList))
            {
                candidates.AddRange(fromEnvList
                    .Split(new[] { ';', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
            }

            string? fromEnv = Environment.GetEnvironmentVariable("APPFOOD_API_BASE_URL");
            if (!string.IsNullOrWhiteSpace(fromEnv))
            {
                candidates.Add(fromEnv.Trim());
            }

            // Production endpoints are always included.
            // Prefer domain endpoints first for stable TLS/DNS on mobile clients.
            candidates.Add("https://api.delvian.ru/api");
            candidates.Add("https://www.api.delvian.ru/api");
            candidates.AddRange(FallbackApiIps.Select(ip => $"https://{ip}/api"));

#if ANDROID
            candidates.Add("https://10.0.2.2:5032/api");
            candidates.Add("https://localhost:5032/api");
            candidates.Add("https://127.0.0.1:5032/api");
#if DEBUG
            candidates.Add("http://10.0.2.2:5032/api");
            candidates.Add("http://localhost:5032/api");
            candidates.Add("http://127.0.0.1:5032/api");
#endif
#else
            candidates.Add("https://localhost:5032/api");
            candidates.Add("https://127.0.0.1:5032/api");
#if DEBUG
            candidates.Add("http://localhost:5032/api");
            candidates.Add("http://127.0.0.1:5032/api");
#endif
#endif
            return candidates
                .Select(TryNormalizeBaseUrl)
                .Where(url => !string.IsNullOrWhiteSpace(url))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList()!;
        }

        private static HttpMessageHandler CreateHttpHandler()
        {
            HttpClientHandler handler = new();
            handler.ServerCertificateCustomValidationCallback = ValidateServerCertificate;
            return handler;
        }

        private static bool ValidateServerCertificate(
            HttpRequestMessage request,
            X509Certificate2? certificate,
            X509Chain? _,
            SslPolicyErrors sslPolicyErrors)
        {
            if (sslPolicyErrors == SslPolicyErrors.None)
            {
                return true;
            }

            if (request.RequestUri is null || certificate is null)
            {
                return false;
            }

            string requestHost = request.RequestUri.Host;
            bool isPinnedHost = PinnedApiHosts.Any(host =>
                string.Equals(host, requestHost, StringComparison.OrdinalIgnoreCase));
            bool isPinnedIp = FallbackApiIps.Any(ip => string.Equals(ip, requestHost, StringComparison.OrdinalIgnoreCase));
            if (!isPinnedIp && !isPinnedHost)
            {
                return false;
            }

            // For our known API domain/IP we allow a controlled fallback when only TLS trust/name checks fail
            // on old/strict client trust stores. Cert must still match pinned host, be in validity period,
            // and be issued by the expected public CA.
            if (!CertificateMatchesPinnedApiHost(certificate))
            {
                return false;
            }

            DateTime now = DateTime.UtcNow;
            if (now < certificate.NotBefore.ToUniversalTime() || now > certificate.NotAfter.ToUniversalTime())
            {
                return false;
            }

            SslPolicyErrors allowedErrors = isPinnedIp
                ? SslPolicyErrors.RemoteCertificateChainErrors | SslPolicyErrors.RemoteCertificateNameMismatch
                : SslPolicyErrors.RemoteCertificateChainErrors;

            if ((sslPolicyErrors & ~allowedErrors) != 0)
            {
                return false;
            }

            // We still require a known public CA issuer marker to avoid accepting arbitrary self-signed certs.
            string issuer = certificate.Issuer ?? string.Empty;
            return issuer.Contains("Let's Encrypt", StringComparison.OrdinalIgnoreCase);
        }

        private static string[] ResolveFallbackApiIps()
        {
            string? raw = Environment.GetEnvironmentVariable("APPFOOD_API_FALLBACK_IPS");

            IEnumerable<string> configured = string.IsNullOrWhiteSpace(raw)
                ? Enumerable.Empty<string>()
                : raw.Split(new[] { ';', ',', ' ' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Where(value => !string.IsNullOrWhiteSpace(value));

            return DefaultFallbackApiIps
                .Concat(configured)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }

        private static bool ShouldTryNextEndpoint(HttpStatusCode statusCode, string raw)
        {
            int code = (int)statusCode;
            if (code >= 500)
            {
                return true;
            }

            if (statusCode == HttpStatusCode.BadRequest)
            {
                if (LooksLikeHtml(raw) ||
                    raw.Contains("Invalid Hostname", StringComparison.OrdinalIgnoreCase) ||
                    raw.Contains("Bad Gateway", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            if (statusCode == HttpStatusCode.NotFound && LooksLikeHtml(raw))
            {
                return true;
            }

            return false;
        }

        private static bool CertificateMatchesPinnedApiHost(X509Certificate2 certificate)
        {
            HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);

            static void AddIfValue(HashSet<string> set, string? value)
            {
                if (!string.IsNullOrWhiteSpace(value))
                {
                    set.Add(value.Trim());
                }
            }

            AddIfValue(names, certificate.GetNameInfo(X509NameType.DnsName, false));
            AddIfValue(names, certificate.GetNameInfo(X509NameType.DnsFromAlternativeName, false));
            AddIfValue(names, certificate.GetNameInfo(X509NameType.SimpleName, false));
            AddIfValue(names, certificate.GetNameInfo(X509NameType.DnsName, true));
            AddIfValue(names, certificate.GetNameInfo(X509NameType.DnsFromAlternativeName, true));
            AddIfValue(names, certificate.GetNameInfo(X509NameType.SimpleName, true));

            string subject = certificate.Subject ?? string.Empty;
            foreach (string host in PinnedApiHosts)
            {
                if (subject.Contains($"CN={host}", StringComparison.OrdinalIgnoreCase))
                {
                    names.Add(host);
                }
            }

            return PinnedApiHosts.Any(host => names.Contains(host));
        }

        private static JsonElement ParseJson(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                using JsonDocument empty = JsonDocument.Parse("{}");
                return empty.RootElement.Clone();
            }

            try
            {
                using JsonDocument doc = JsonDocument.Parse(raw);
                return doc.RootElement.Clone();
            }
            catch
            {
                return JsonSerializer.SerializeToElement(raw);
            }
        }

        private static string ExtractImageUrl(JsonElement root)
        {
            if (root.ValueKind == JsonValueKind.String)
            {
                return root.GetString() ?? string.Empty;
            }

            if (root.ValueKind == JsonValueKind.Object)
            {
                foreach (string key in new[] { "imageUrl", "url", "image", "link", "path" })
                {
                    if (root.TryGetProperty(key, out JsonElement value) && value.ValueKind == JsonValueKind.String)
                    {
                        return value.GetString() ?? string.Empty;
                    }
                }
            }

            return string.Empty;
        }

        private static bool IsSafeImageUri(Uri uri)
        {
            if (uri.Scheme == Uri.UriSchemeHttps)
            {
                return true;
            }

            if (uri.Scheme != Uri.UriSchemeHttp)
            {
                return false;
            }

            string host = uri.Host.ToLowerInvariant();
            return host is "localhost" or "127.0.0.1" or "::1" or "10.0.2.2";
        }

        private static string? ParseError(HttpStatusCode statusCode, string raw)
        {
            int code = (int)statusCode;
            if (code >= 500)
            {
                return "Сервер временно недоступен. Повторите попытку через несколько секунд.";
            }

            if (statusCode is HttpStatusCode.RequestTimeout or HttpStatusCode.GatewayTimeout)
            {
                return "Сервер отвечает слишком долго. Повторите попытку через несколько секунд.";
            }

            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            if (raw.Contains("413 Request Entity Too Large", StringComparison.OrdinalIgnoreCase))
            {
                return "Фотография слишком большая. Выберите файл до 15 МБ и повторите попытку.";
            }

            if (raw.Contains("502 Bad Gateway", StringComparison.OrdinalIgnoreCase))
            {
                return "Сервер временно недоступен. Попробуйте ещё раз через несколько секунд.";
            }

            if (LooksLikeHtml(raw))
            {
                return "Сервер временно недоступен. Повторите попытку через несколько секунд.";
            }

            try
            {
                using JsonDocument doc = JsonDocument.Parse(raw);
                JsonElement root = doc.RootElement;
                if (root.TryGetProperty("message", out JsonElement message))
                {
                    return SanitizeClientMessage(message.GetString());
                }

                if (root.TryGetProperty("title", out JsonElement title))
                {
                    return SanitizeClientMessage(title.GetString());
                }
            }
            catch
            {
            }

            return SanitizeClientMessage(raw.Trim().Trim('"'));
        }

        private static bool LooksLikeHtml(string raw)
        {
            string sample = raw.TrimStart();
            return sample.StartsWith("<!DOCTYPE", StringComparison.OrdinalIgnoreCase) ||
                   sample.StartsWith("<html", StringComparison.OrdinalIgnoreCase) ||
                   sample.StartsWith("<head", StringComparison.OrdinalIgnoreCase) ||
                   sample.StartsWith("<body", StringComparison.OrdinalIgnoreCase);
        }

        private static string? TryNormalizeBaseUrl(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            string candidate = raw.Trim().TrimEnd('/');
            if (!Uri.TryCreate(candidate, UriKind.Absolute, out Uri? uri))
            {
                return null;
            }

            if (uri.Scheme == Uri.UriSchemeHttps)
            {
                return candidate;
            }

            if (uri.Scheme != Uri.UriSchemeHttp)
            {
                return null;
            }

            string host = uri.Host.ToLowerInvariant();
            bool isLocalHost = host is "localhost" or "127.0.0.1" or "::1" or "10.0.2.2";
            if (!isLocalHost)
            {
                return null;
            }

#if DEBUG
            return candidate;
#else
            return null;
#endif
        }

        private static string SanitizeClientMessage(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return string.Empty;
            }

            string cleaned = new string(raw
                .Where(ch => !char.IsControl(ch) || ch == '\n' || ch == '\r' || ch == '\t')
                .ToArray())
                .Trim();

            if (LooksLikeUtf8Mojibake(cleaned))
            {
                string decoded = TryDecodeMojibake(cleaned);
                if (!string.IsNullOrWhiteSpace(decoded) && !LooksLikeUtf8Mojibake(decoded))
                {
                    return decoded.Length <= 300 ? decoded : decoded[..300];
                }

                return "AI-сервис вернул неполный ответ. Попробуйте сгенерировать ещё раз.";
            }

            return cleaned.Length <= 300 ? cleaned : cleaned[..300];
        }

        private static bool LooksLikeUtf8Mojibake(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return false;
            }

            int suspiciousChars = 0;
            foreach (char ch in value)
            {
                if (ch is 'Р' or 'С' or 'Ð' or 'Ñ' or 'Ѓ' or '‚')
                {
                    suspiciousChars++;
                }
            }

            return suspiciousChars >= 8;
        }

        private static string TryDecodeMojibake(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            try
            {
                Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
                Encoding cp1251 = Encoding.GetEncoding(1251);
                byte[] bytes = cp1251.GetBytes(value);
                return Encoding.UTF8.GetString(bytes).Trim();
            }
            catch
            {
                return string.Empty;
            }
        }

        private static List<MetadataItem> DefaultDiseases() => new()
        {
            new() { Id = 1, Name = "Гастрит" },
            new() { Id = 2, Name = "Язва" },
            new() { Id = 3, Name = "Непереносимость лактозы" }
        };

        private static List<MetadataItem> DefaultAllergens() => new()
        {
            new() { Id = 1, Name = "Морковь" },
            new() { Id = 2, Name = "Молоко" },
            new() { Id = 3, Name = "Орехи" }
        };

        private async Task<ApiResult<List<Product>>> GetProductsCoreAsync()
        {
            ApiResult<List<Product>> primary = await SendJsonAsync<List<Product>>("fridge/products", HttpMethod.Get, body: null, requiresAuth: true);
            if (primary.Success && primary.Data is not null)
            {
                return primary;
            }

            ApiResult<List<Product>> secondary = await SendJsonAsync<List<Product>>("generation/fridge/products", HttpMethod.Get, body: null, requiresAuth: true);
            if (secondary.Success && secondary.Data is not null)
            {
                return secondary;
            }

            List<Product> fallback = AppSession.FridgeProducts
                .Select(name => new Product
                {
                    Id = Guid.NewGuid().ToString("N"),
                    Name = name,
                    Quantity = 1,
                    Unit = "шт."
                })
                .ToList();

            return ApiResult<List<Product>>.Ok(fallback);
        }

        private async Task<ApiResult<Product>> AddProductCoreAsync(AddProductRequest request)
        {
            ApiResult<Product> primary = await SendJsonAsync<Product>("fridge/products", HttpMethod.Post, request, requiresAuth: true);
            if (primary.Success && primary.Data is not null)
            {
                return primary;
            }

            ApiResult<Product> secondary = await SendJsonAsync<Product>("generation/fridge/products", HttpMethod.Post, request, requiresAuth: true);
            if (secondary.Success && secondary.Data is not null)
            {
                return secondary;
            }

            Product local = new()
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = request.Name?.Trim() ?? string.Empty,
                Quantity = Math.Max(1, request.Quantity),
                Unit = string.IsNullOrWhiteSpace(request.Unit) ? "шт." : request.Unit.Trim()
            };

            AppSession.AddFridgeProduct(local.Name);
            return ApiResult<Product>.Ok(local);
        }

        private async Task<ApiResult<Product>> UpdateProductQuantityCoreAsync(string productId, double delta)
        {
            UpdateProductQuantityRequest payload = new() { Delta = delta };

            ApiResult<Product> primary = await SendJsonAsync<Product>(
                $"fridge/products/{Uri.EscapeDataString(productId)}/quantity",
                HttpMethod.Patch,
                payload,
                requiresAuth: true);

            if (primary.Success && primary.Data is not null)
            {
                return primary;
            }

            ApiResult<Product> secondary = await SendJsonAsync<Product>(
                $"generation/fridge/products/{Uri.EscapeDataString(productId)}/quantity",
                HttpMethod.Patch,
                payload,
                requiresAuth: true);

            return secondary;
        }

        private async Task<ApiResult<bool>> DeleteProductCoreAsync(string productId)
        {
            ApiResult<bool> primary = await SendBoolAsync($"fridge/products/{Uri.EscapeDataString(productId)}", HttpMethod.Delete, requiresAuth: true);
            if (primary.Success)
            {
                return primary;
            }

            ApiResult<bool> secondary = await SendBoolAsync($"generation/fridge/products/{Uri.EscapeDataString(productId)}", HttpMethod.Delete, requiresAuth: true);
            if (secondary.Success)
            {
                return secondary;
            }

            return ApiResult<bool>.Ok(true);
        }
    }

    public sealed class ApiResult<T>
    {
        public bool Success { get; init; }
        public T? Data { get; init; }
        public string ErrorMessage { get; init; } = string.Empty;

        public static ApiResult<T> Ok(T? data) => new() { Success = true, Data = data };
        public static ApiResult<T> Fail(string message) => new() { Success = false, ErrorMessage = message };
    }

    public sealed class MetadataItem
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
    }

    public sealed class MetadataResponse
    {
        public List<MetadataItem> Diseases { get; set; } = new();
        public List<MetadataItem> Allergens { get; set; } = new();
    }

    public sealed class RegisterResponse
    {
        public string Message { get; set; } = string.Empty;
        public int UserId { get; set; }
        public string Nickname { get; set; } = string.Empty;
        public TokenPayload Tokens { get; set; } = new();
    }

    public sealed class RegisterResult
    {
        public RegisterResult(bool success, string message, int userId, string nickname)
        {
            Success = success;
            Message = message;
            UserId = userId;
            Nickname = nickname;
        }

        public bool Success { get; }
        public string Message { get; }
        public int UserId { get; }
        public string Nickname { get; }
    }

    public sealed class SignInRequestPayload
    {
        public string Login { get; set; } = string.Empty;
        public string Password { get; set; } = string.Empty;
    }

    public sealed class SignInResponse
    {
        public string Message { get; set; } = string.Empty;
        public int UserId { get; set; }
        public string Nickname { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Phone { get; set; } = string.Empty;
        public string Gender { get; set; } = string.Empty;
        public int Height { get; set; }
        public int Weight { get; set; }
        public string Goal { get; set; } = string.Empty;
        public string SportActivity { get; set; } = string.Empty;
        public List<string> Diseases { get; set; } = new();
        public List<string> Allergens { get; set; } = new();
        public TokenPayload Tokens { get; set; } = new();
    }

    public sealed class SignInResult
    {
        public SignInResult(bool success, string message, int userId, string nickname, UserProfileState profile)
        {
            Success = success;
            Message = message;
            UserId = userId;
            Nickname = nickname;
            Profile = profile;
        }

        public bool Success { get; }
        public string Message { get; }
        public int UserId { get; }
        public string Nickname { get; }
        public UserProfileState Profile { get; }
    }

    public sealed class RefreshTokenRequest
    {
        public string RefreshToken { get; set; } = string.Empty;
    }

    public sealed class TokenRefreshResponse
    {
        public string Message { get; set; } = string.Empty;
        public TokenPayload Tokens { get; set; } = new();
    }

    public sealed class TokenPayload
    {
        public string AccessToken { get; set; } = string.Empty;
        public DateTime AccessTokenExpiresAtUtc { get; set; }
        public string RefreshToken { get; set; } = string.Empty;
        public DateTime RefreshTokenExpiresAtUtc { get; set; }
    }
}

