using System;
using System.Security.Cryptography;
using System.Threading.Tasks;
using FourTaste.ApplicationCore.Entities;
using FourTaste.ApplicationCore.Interfaces;
using FourTaste.ApplicationCore.Models;
using FourTaste.ApplicationCore.Results;
using Serilog;

namespace FourTaste.ApplicationCore.Services
{
    public sealed class RecipeShareService : IRecipeShareService
    {
        private const string SchemePrefix = "fourtaste://recipe/";

        private readonly IRecipeShareRepository _shareRepository;
        private readonly IRecipeRepository _recipeRepository;
        private readonly IUserRepository _userRepository;
        private readonly ILogger _logger;

        public RecipeShareService(
            IRecipeShareRepository shareRepository,
            IRecipeRepository recipeRepository,
            IUserRepository userRepository,
            ILogger logger)
        {
            _shareRepository = shareRepository ?? throw new ArgumentNullException(nameof(shareRepository));
            _recipeRepository = recipeRepository ?? throw new ArgumentNullException(nameof(recipeRepository));
            _userRepository = userRepository ?? throw new ArgumentNullException(nameof(userRepository));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<Result<string>> GeneratePrivateRecipeShareLinkAsync(
            int recipeId,
            int ownerUserId,
            string recipientIdentifier)
        {
            if (recipeId <= 0 || ownerUserId <= 0)
            {
                _logger.Warning("Генерація посилання: некоректні дані (RecipeId: {RecipeId}, UserId: {UserId}).", recipeId, ownerUserId);
                return Result<string>.Failure("Некоректні дані рецепта або користувача.");
            }

            string normalizedRecipient = (recipientIdentifier ?? string.Empty).Trim();

            var recipe = await _recipeRepository.GetByIdAsync(recipeId);
            if (recipe is null)
            {
                _logger.Warning("Генерація посилання: рецепт {RecipeId} не знайдено.", recipeId);
                return Result<string>.Failure("Рецепт не знайдено.");
            }

            bool isOwner = recipe.UserId == ownerUserId;
            bool isAdmin = false;

            if (!isOwner && !recipe.IsPublic)
            {
                var actor = await _userRepository.GetByIdAsync(ownerUserId);
                isAdmin = actor?.Role == UserRole.Admin;
            }

            if (!isOwner && !isAdmin && !recipe.IsPublic)
            {
                _logger.Warning("Генерація посилання: користувач {UserId} не є власником приватного рецепта {RecipeId} або адміном.", ownerUserId, recipeId);
                return Result<string>.Failure("Ділитися приватним рецептом може лише його автор.");
            }

            string token = GenerateToken();
            var grant = new RecipeShareGrant
            {
                Token = token,
                RecipeId = recipeId,
                OwnerUserId = ownerUserId,
                RecipientIdentifier = normalizedRecipient,
                CreatedAtUtc = DateTime.UtcNow,
            };

            await _shareRepository.AddAsync(grant);

            string shareLink = string.IsNullOrWhiteSpace(normalizedRecipient)
                ? $"{SchemePrefix}{recipeId}?token={token}"
                : $"{SchemePrefix}{recipeId}?to={Uri.EscapeDataString(normalizedRecipient)}&token={token}";

            _logger.Information("Згенеровано приватне посилання для рецепта {RecipeId} користувачем {UserId}.", recipeId, ownerUserId);
            return Result<string>.Success(shareLink);
        }

        public async Task<Result<RecipeDetails>> ResolveSharedRecipeLinkAsync(
            string linkOrToken,
            int? viewerUserId)
        {
            if (string.IsNullOrWhiteSpace(linkOrToken))
            {
                return Result<RecipeDetails>.Failure("Посилання або токен доступу порожні.");
            }

            string? token = ExtractToken(linkOrToken.Trim());
            if (string.IsNullOrWhiteSpace(token))
            {
                return Result<RecipeDetails>.Failure("Посилання недійсне.");
            }

            var grant = await _shareRepository.GetByTokenAsync(token);
            if (grant is null)
            {
                _logger.Warning("Відкриття за посиланням: токен не знайдено.");
                return Result<RecipeDetails>.Failure("Посилання недійсне або рецепт більше недоступний.");
            }

            var accessResult = await ValidateRecipientAccessAsync(grant, viewerUserId);
            if (accessResult.IsFailure)
            {
                return Result<RecipeDetails>.Failure(accessResult.Error!);
            }

            var recipe = await _recipeRepository.GetByIdAsync(grant.RecipeId);
            if (recipe is null)
            {
                return Result<RecipeDetails>.Failure("Рецепт не знайдено.");
            }

            string authorName = string.IsNullOrWhiteSpace(recipe.AuthorUsername)
                ? "Невідомий автор"
                : recipe.AuthorUsername;

            _logger.Information("Рецепт {RecipeId} відкрито за посиланням (глядач: {ViewerUserId}).", recipe.Id, viewerUserId);

            return Result<RecipeDetails>.Success(new RecipeDetails
            {
                Recipe = recipe,
                AuthorName = authorName,
            });
        }

        private static string? ExtractToken(string input)
        {
            if (Uri.TryCreate(input, UriKind.Absolute, out var uri))
            {
                string query = uri.Query.TrimStart('?');
                foreach (string part in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] kv = part.Split('=', 2);
                    if (kv.Length == 2 && kv[0].Equals("token", StringComparison.OrdinalIgnoreCase))
                    {
                        return Uri.UnescapeDataString(kv[1]).Trim();
                    }
                }
            }

            int tokenIdx = input.IndexOf("token=", StringComparison.OrdinalIgnoreCase);
            if (tokenIdx >= 0)
            {
                string afterToken = input[(tokenIdx + "token=".Length)..];
                int ampIdx = afterToken.IndexOf('&');
                string rawToken = ampIdx >= 0 ? afterToken[..ampIdx] : afterToken;
                return Uri.UnescapeDataString(rawToken).Trim();
            }

            if (!input.Contains(' ') && !input.Contains('/'))
            {
                return input;
            }

            return null;
        }

        private static string GenerateToken()
        {
            byte[] bytes = RandomNumberGenerator.GetBytes(16);
            return Convert.ToHexString(bytes).ToLowerInvariant();
        }

        private async Task<Result> ValidateRecipientAccessAsync(RecipeShareGrant grant, int? viewerUserId)
        {
            if (string.IsNullOrWhiteSpace(grant.RecipientIdentifier))
            {
                return Result.Success();
            }

            if (!viewerUserId.HasValue || viewerUserId.Value <= 0)
            {
                return Result.Failure("Увійдіть у свій акаунт, щоб відкрити приватний рецепт за посиланням.");
            }

            if (viewerUserId.Value == grant.OwnerUserId)
            {
                return Result.Success();
            }

            var viewer = await _userRepository.GetByIdAsync(viewerUserId.Value);
            if (viewer is null)
            {
                return Result.Failure("Користувача не знайдено.");
            }

            if (viewer.Role == UserRole.Admin)
            {
                return Result.Success();
            }

            string target = grant.RecipientIdentifier.Trim().ToLowerInvariant();
            string? username = viewer.Username?.Trim().ToLowerInvariant();
            string? email = viewer.Email?.Trim().ToLowerInvariant();
            string? name = viewer.Name?.Trim().ToLowerInvariant();
            string idStr = viewer.ID.ToString();

            bool matchesRecipient =
                (!string.IsNullOrEmpty(username) && (username == target || $"@{username}" == target)) ||
                (!string.IsNullOrEmpty(email) && email == target) ||
                (!string.IsNullOrEmpty(name) && name == target) ||
                idStr == target;

            return matchesRecipient
                ? Result.Success()
                : Result.Failure($"Це посилання призначене для користувача «{grant.RecipientIdentifier}».");
        }
    }
}