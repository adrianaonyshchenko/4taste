using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using FourTaste.ApplicationCore.Entities;
using FourTaste.ApplicationCore.Interfaces;
using FourTaste.ApplicationCore.Models;
using FourTaste.ApplicationCore.Results;
using FourTaste.ApplicationCore.Services;
using FourTaste.WPF.Services;
using FourTaste.WPF.ViewModels;
using Moq;
using Serilog;
using Xunit;

namespace FourTaste.Tests
{
    /// <summary>
    /// Імітація спільної БД: один екземпляр можна передати двом сервісам,
    /// щоб змоделювати двох користувачів на різних комп'ютерах.
    /// </summary>
    internal sealed class InMemoryShareRepository : IRecipeShareRepository
    {
        public List<RecipeShareGrant> Items { get; } = new();

        public Task AddAsync(RecipeShareGrant grant)
        {
            Items.Add(grant);
            return Task.CompletedTask;
        }

        public Task<RecipeShareGrant?> GetByTokenAsync(string token)
        {
            string normalized = token.Trim().ToLowerInvariant();
            return Task.FromResult(Items.FirstOrDefault(g => g.Token == normalized));
        }
    }

    public class RecipeShareServiceTests
    {
        private const int RecipeId = 5;
        private const int OwnerId = 1;

        private readonly Mock<IRecipeRepository> _recipes = new();
        private readonly Mock<IUserRepository> _users = new();
        private readonly InMemoryShareRepository _shares = new();

        private RecipeShareService CreateService(InMemoryShareRepository? shares = null) =>
            new(
                shares ?? _shares,
                _recipes.Object,
                _users.Object,
                new LoggerConfiguration().CreateLogger());

        private void SetupRecipe(int id = RecipeId, int ownerId = OwnerId, string author = "chef")
        {
            _recipes
                .Setup(r => r.GetByIdAsync(id))
                .ReturnsAsync(new Recipe { Id = id, UserId = ownerId, IsPublic = false, AuthorUsername = author });
        }

        private void SetupUser(User user)
        {
            _users.Setup(r => r.GetByIdAsync(user.ID)).ReturnsAsync(user);
        }

        private static User Anna() => new User { ID = 7, Username = "anna", Email = "anna@mail.com", Name = "Анна" };

        private async Task<string> SeedGrantAsync(string recipient = "", int recipeId = RecipeId, int ownerId = OwnerId)
        {
            string token = Guid.NewGuid().ToString("N");
            await _shares.AddAsync(new RecipeShareGrant
            {
                Token = token,
                RecipeId = recipeId,
                OwnerUserId = ownerId,
                RecipientIdentifier = recipient,
                CreatedAtUtc = DateTime.UtcNow,
            });
            return token;
        }

        [Theory]
        [InlineData(0, 1)]
        [InlineData(-1, 1)]
        [InlineData(1, 0)]
        [InlineData(1, -5)]
        public async Task Generate_InvalidIds_ReturnsFailure_AndSavesNothing(int recipeId, int ownerId)
        {
            var result = await CreateService().GeneratePrivateRecipeShareLinkAsync(recipeId, ownerId, string.Empty);

            Assert.True(result.IsFailure);
            Assert.Empty(_shares.Items);
        }

        [Fact]
        public async Task Generate_RecipeNotFound_ReturnsFailure()
        {
            _recipes.Setup(r => r.GetByIdAsync(RecipeId)).ReturnsAsync((Recipe?)null);

            var result = await CreateService().GeneratePrivateRecipeShareLinkAsync(RecipeId, OwnerId, string.Empty);

            Assert.True(result.IsFailure);
            Assert.Empty(_shares.Items);
        }

        [Fact]
        public async Task Generate_NotOwnerAndNotAdmin_ReturnsFailure()
        {
            SetupRecipe(ownerId: OwnerId);
            SetupUser(new User { ID = 99, Username = "stranger" });

            var result = await CreateService().GeneratePrivateRecipeShareLinkAsync(RecipeId, 99, string.Empty);

            Assert.True(result.IsFailure);
            Assert.Empty(_shares.Items);
        }

        [Fact]
        public async Task Generate_PublicRecipe_NotOwner_ReturnsLinkAndSavesGrant()
        {
            _recipes
                .Setup(r => r.GetByIdAsync(RecipeId))
                .ReturnsAsync(new Recipe { Id = RecipeId, UserId = OwnerId, IsPublic = true });

            var result = await CreateService().GeneratePrivateRecipeShareLinkAsync(RecipeId, 99, string.Empty);

            Assert.True(result.IsSuccess);
            var grant = Assert.Single(_shares.Items);
            Assert.Equal(99, grant.OwnerUserId);
        }

        [Fact]
        public async Task Generate_Owner_ReturnsLinkWithToken_AndSavesGrantToRepository()
        {
            SetupRecipe();

            var result = await CreateService().GeneratePrivateRecipeShareLinkAsync(RecipeId, OwnerId, string.Empty);

            Assert.True(result.IsSuccess);
            Assert.StartsWith($"fourtaste://recipe/{RecipeId}?token=", result.Value);

            var grant = Assert.Single(_shares.Items);
            Assert.Equal(RecipeId, grant.RecipeId);
            Assert.Equal(OwnerId, grant.OwnerUserId);
            Assert.Equal(32, grant.Token.Length);
            Assert.EndsWith(grant.Token, result.Value);
        }

        [Fact]
        public async Task Generate_Admin_CanCreateLinkForForeignRecipe()
        {
            SetupRecipe(ownerId: OwnerId);
            SetupUser(new User { ID = 50, Username = "boss", Role = UserRole.Admin });

            var result = await CreateService().GeneratePrivateRecipeShareLinkAsync(RecipeId, 50, string.Empty);

            Assert.True(result.IsSuccess);
            Assert.Single(_shares.Items);
        }

        [Fact]
        public async Task Generate_WithRecipient_TrimsAndEscapesRecipientInLink()
        {
            SetupRecipe();

            var result = await CreateService().GeneratePrivateRecipeShareLinkAsync(RecipeId, OwnerId, "  @anna  ");

            Assert.True(result.IsSuccess);
            Assert.Contains("to=%40anna", result.Value);
            Assert.Equal("@anna", Assert.Single(_shares.Items).RecipientIdentifier);
        }

        [Fact]
        public async Task Generate_CalledTwice_ProducesDifferentTokens()
        {
            SetupRecipe();
            var service = CreateService();

            await service.GeneratePrivateRecipeShareLinkAsync(RecipeId, OwnerId, string.Empty);
            await service.GeneratePrivateRecipeShareLinkAsync(RecipeId, OwnerId, string.Empty);

            Assert.Equal(2, _shares.Items.Select(g => g.Token).Distinct().Count());
        }

        // ---------- ResolveSharedRecipeLinkAsync ----------

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        public async Task Resolve_EmptyInput_ReturnsFailure(string input)
        {
            var result = await CreateService().ResolveSharedRecipeLinkAsync(input, null);

            Assert.True(result.IsFailure);
        }

        [Fact]
        public async Task Resolve_UnknownToken_ReturnsFailure()
        {
            SetupRecipe();

            var result = await CreateService().ResolveSharedRecipeLinkAsync("fourtaste://recipe/5?token=deadbeef", null);

            Assert.True(result.IsFailure);
        }

        [Fact]
        public async Task Resolve_LinkWithoutRecipient_AnonymousViewer_ReturnsRecipe()
        {
            SetupRecipe();
            string token = await SeedGrantAsync();

            var result = await CreateService().ResolveSharedRecipeLinkAsync($"fourtaste://recipe/{RecipeId}?token={token}", null);

            Assert.True(result.IsSuccess);
            Assert.Equal(RecipeId, result.Value!.Recipe.Id);
            Assert.Equal("chef", result.Value.AuthorName);
        }

        [Fact]
        public async Task Resolve_AcceptsBareToken()
        {
            SetupRecipe();
            string token = await SeedGrantAsync();

            var result = await CreateService().ResolveSharedRecipeLinkAsync(token, null);

            Assert.True(result.IsSuccess);
        }

        [Fact]
        public async Task Resolve_AuthorWithoutUsername_UsesUnknownAuthorLabel()
        {
            SetupRecipe(author: string.Empty);
            string token = await SeedGrantAsync();

            var result = await CreateService().ResolveSharedRecipeLinkAsync(token, null);

            Assert.True(result.IsSuccess);
            Assert.Equal("Невідомий автор", result.Value!.AuthorName);
        }

        [Fact]
        public async Task Resolve_RecipientBoundLink_AnonymousViewer_AsksToLogIn()
        {
            SetupRecipe();
            string token = await SeedGrantAsync(recipient: "anna");

            var result = await CreateService().ResolveSharedRecipeLinkAsync(token, null);

            Assert.True(result.IsFailure);
            Assert.Contains("Увійдіть", result.Error);
        }

        [Fact]
        public async Task Resolve_RecipientBoundLink_Owner_HasAccess()
        {
            SetupRecipe();
            string token = await SeedGrantAsync(recipient: "anna");

            var result = await CreateService().ResolveSharedRecipeLinkAsync(token, OwnerId);

            Assert.True(result.IsSuccess);
        }

        [Theory]
        [InlineData("anna")]
        [InlineData("@anna")]
        [InlineData("ANNA@mail.com")]
        [InlineData("Анна")]
        [InlineData("7")]
        public async Task Resolve_RecipientBoundLink_MatchingViewer_HasAccess(string recipient)
        {
            SetupRecipe();
            SetupUser(Anna());
            string token = await SeedGrantAsync(recipient: recipient);

            var result = await CreateService().ResolveSharedRecipeLinkAsync(token, 7);

            Assert.True(result.IsSuccess);
        }

        [Fact]
        public async Task Resolve_RecipientBoundLink_WrongViewer_ReturnsFailureWithRecipientName()
        {
            SetupRecipe();
            SetupUser(new User { ID = 99, Username = "stranger", Email = "s@mail.com", Name = "Чужий" });
            string token = await SeedGrantAsync(recipient: "anna");

            var result = await CreateService().ResolveSharedRecipeLinkAsync(token, 99);

            Assert.True(result.IsFailure);
            Assert.Contains("anna", result.Error);
        }

        [Fact]
        public async Task Resolve_RecipientBoundLink_AdminViewer_HasAccess()
        {
            SetupRecipe();
            SetupUser(new User { ID = 50, Username = "boss", Role = UserRole.Admin });
            string token = await SeedGrantAsync(recipient: "anna");

            var result = await CreateService().ResolveSharedRecipeLinkAsync(token, 50);

            Assert.True(result.IsSuccess);
        }

        [Fact]
        public async Task Resolve_RecipientBoundLink_ViewerNotInDatabase_ReturnsFailure()
        {
            SetupRecipe();
            _users.Setup(r => r.GetByIdAsync(123)).ReturnsAsync((User?)null);
            string token = await SeedGrantAsync(recipient: "anna");

            var result = await CreateService().ResolveSharedRecipeLinkAsync(token, 123);

            Assert.True(result.IsFailure);
        }

        [Fact]
        public async Task Resolve_RecipeDeletedAfterSharing_ReturnsFailure()
        {
            _recipes.Setup(r => r.GetByIdAsync(RecipeId)).ReturnsAsync((Recipe?)null);
            string token = await SeedGrantAsync();

            var result = await CreateService().ResolveSharedRecipeLinkAsync(token, null);

            Assert.True(result.IsFailure);
        }

        [Fact]
        public async Task Link_CreatedByOneServiceInstance_OpensInAnotherInstanceWithSameDatabase()
        {
            SetupRecipe();

            var ownersApp = CreateService(_shares);
            var link = await ownersApp.GeneratePrivateRecipeShareLinkAsync(RecipeId, OwnerId, string.Empty);

            var recipientsApp = CreateService(_shares);
            var opened = await recipientsApp.ResolveSharedRecipeLinkAsync(link.Value!, null);

            Assert.True(opened.IsSuccess);
            Assert.Equal(RecipeId, opened.Value!.Recipe.Id);
        }

        [Fact]
        public async Task Link_WithRecipient_OpensOnlyForThatRecipient_AcrossInstances()
        {
            SetupRecipe();
            SetupUser(Anna());
            SetupUser(new User { ID = 99, Username = "stranger", Email = "s@mail.com", Name = "Чужий" });

            var link = await CreateService().GeneratePrivateRecipeShareLinkAsync(RecipeId, OwnerId, "@anna");

            var forAnna = await CreateService().ResolveSharedRecipeLinkAsync(link.Value!, 7);
            var forStranger = await CreateService().ResolveSharedRecipeLinkAsync(link.Value!, 99);

            Assert.True(forAnna.IsSuccess);
            Assert.True(forStranger.IsFailure);
        }
    }

    public class RecipeDetailsViewModelShareTests
    {
        private const int RecipeId = 5;
        private const int UserId = 1;
        private const string Pending = "Генеруємо посилання...";

        private readonly Mock<IRecipeShareService> _share = new();
        private readonly Mock<IClipboardService> _clipboard = new();

        public RecipeDetailsViewModelShareTests()
        {
            _clipboard.Setup(c => c.TrySetText(It.IsAny<string>())).Returns(true);
        }

        private RecipeDetailsViewModel CreateViewModel(bool withShareService = true)
        {
            var vm = new RecipeDetailsViewModel(
                new RecipeScalingService(),
                withShareService ? _share.Object : null,
                _clipboard.Object);
            vm.SetShareContext(RecipeId, UserId);
            return vm;
        }

        private static void Execute(RelayCommand command) => ((ICommand)command).Execute(null);

        private static bool CanExecute(RelayCommand command) => ((ICommand)command).CanExecute(null);

        /// <summary>Команда запускає асинхронний метод без await, тому чекаємо на результат.</summary>
        private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 3000)
        {
            var sw = Stopwatch.StartNew();
            while (!condition())
            {
                if (sw.ElapsedMilliseconds > timeoutMs)
                {
                    throw new TimeoutException("Умова не виконалась вчасно.");
                }

                await Task.Delay(10);
            }
        }

        private static Task WaitForStatusAsync(RecipeDetailsViewModel vm) =>
            WaitUntilAsync(() => !string.IsNullOrEmpty(vm.ShareStatusMessage) && vm.ShareStatusMessage != Pending);

        // ---------- Commands ----------

        [Fact]
        public async Task GenerateCommand_Success_SetsShareLink_AndCallsServiceWithCurrentUser()
        {
            _share
                .Setup(s => s.GeneratePrivateRecipeShareLinkAsync(RecipeId, UserId, string.Empty))
                .ReturnsAsync(Result<string>.Success("fourtaste://recipe/5?token=abc"));
            var vm = CreateViewModel();

            Execute(vm.GenerateAndCopyShareLinkCommand);
            await WaitUntilAsync(() => vm.HasShareLink);

            Assert.Equal("fourtaste://recipe/5?token=abc", vm.ShareLink);
            _share.Verify(s => s.GeneratePrivateRecipeShareLinkAsync(RecipeId, UserId, string.Empty), Times.Once);
        }

        [Fact]
        public async Task GenerateCommand_ServiceFailure_ShowsErrorFromResult_AndNoLink()
        {
            _share
                .Setup(s => s.GeneratePrivateRecipeShareLinkAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>()))
                .ReturnsAsync(Result<string>.Failure("Рецепт не знайдено."));
            var vm = CreateViewModel();

            Execute(vm.GenerateAndCopyShareLinkCommand);
            await WaitForStatusAsync(vm);

            Assert.Equal("Рецепт не знайдено.", vm.ShareStatusMessage);
            Assert.False(vm.HasShareLink);
        }

        [Fact]
        public async Task GenerateCommand_UserNotLoggedIn_DoesNotCallService()
        {
            var vm = new RecipeDetailsViewModel(new RecipeScalingService(), _share.Object, _clipboard.Object);
            vm.SetShareContext(RecipeId, null);

            Execute(vm.GenerateAndCopyShareLinkCommand);
            await WaitForStatusAsync(vm);

            Assert.Contains("Увійдіть", vm.ShareStatusMessage);
            _share.Verify(
                s => s.GeneratePrivateRecipeShareLinkAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>()),
                Times.Never);
        }

        [Fact]
        public async Task GenerateCommand_InvalidRecipeId_DoesNotCallService()
        {
            var vm = new RecipeDetailsViewModel(new RecipeScalingService(), _share.Object, _clipboard.Object);
            vm.SetShareContext(0, UserId);

            Execute(vm.GenerateAndCopyShareLinkCommand);
            await WaitForStatusAsync(vm);

            Assert.Equal("Некоректний ідентифікатор рецепта.", vm.ShareStatusMessage);
            _share.Verify(
                s => s.GeneratePrivateRecipeShareLinkAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>()),
                Times.Never);
        }

        [Fact]
        public async Task GenerateCommand_ShareServiceMissing_ShowsMessage()
        {
            var vm = CreateViewModel(withShareService: false);

            Execute(vm.GenerateAndCopyShareLinkCommand);
            await WaitForStatusAsync(vm);

            Assert.Equal("Сервіс посилань недоступний.", vm.ShareStatusMessage);
        }

        [Fact]
        public async Task GenerateCommand_ServiceThrows_IsHandled_AndCommandBecomesAvailableAgain()
        {
            _share
                .Setup(s => s.GeneratePrivateRecipeShareLinkAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>()))
                .ThrowsAsync(new InvalidOperationException("db down"));
            var vm = CreateViewModel();

            Execute(vm.GenerateAndCopyShareLinkCommand);
            await WaitForStatusAsync(vm);
            await WaitUntilAsync(() => CanExecute(vm.GenerateAndCopyShareLinkCommand));

            Assert.False(vm.HasShareLink);
            Assert.Contains("Не вдалося", vm.ShareStatusMessage);
        }

        [Fact]
        public async Task GenerateCommand_IsDisabledWhileGenerating()
        {
            var tcs = new TaskCompletionSource<Result<string>>();
            _share
                .Setup(s => s.GeneratePrivateRecipeShareLinkAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>()))
                .Returns(tcs.Task);
            var vm = CreateViewModel();

            Assert.True(CanExecute(vm.GenerateAndCopyShareLinkCommand));

            Execute(vm.GenerateAndCopyShareLinkCommand);
            Assert.False(CanExecute(vm.GenerateAndCopyShareLinkCommand));

            tcs.SetResult(Result<string>.Success("fourtaste://recipe/5?token=abc"));
            await WaitUntilAsync(() => CanExecute(vm.GenerateAndCopyShareLinkCommand));
        }

        [Fact]
        public void CopyExistingShareLinkCommand_IsDisabledUntilLinkExists()
        {
            var vm = CreateViewModel();

            Assert.False(CanExecute(vm.CopyExistingShareLinkCommand));
        }

        [Fact]
        public async Task CopyExistingShareLinkCommand_BecomesEnabledAfterGeneration()
        {
            _share
                .Setup(s => s.GeneratePrivateRecipeShareLinkAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>()))
                .ReturnsAsync(Result<string>.Success("fourtaste://recipe/5?token=abc"));
            var vm = CreateViewModel();

            Execute(vm.GenerateAndCopyShareLinkCommand);
            await WaitUntilAsync(() => vm.HasShareLink);

            Assert.True(CanExecute(vm.CopyExistingShareLinkCommand));
        }

        [Fact]
        public void ToggleSharePanelCommand_FlipsPanelVisibility()
        {
            var vm = CreateViewModel();
            Assert.False(vm.IsSharePanelVisible);

            Execute(vm.ToggleSharePanelCommand);
            Assert.True(vm.IsSharePanelVisible);

            Execute(vm.ToggleSharePanelCommand);
            Assert.False(vm.IsSharePanelVisible);
        }

        [Fact]
        public void ToggleSharePanelCommand_PublicRecipe_ShowsHint()
        {
            var vm = CreateViewModel();
            vm.Initialize(
                new Recipe { Id = RecipeId, IsPublic = true, Servings = 2 },
                new List<Ingredient>(),
                new Dictionary<int, AppliedSubstitutionDto>());

            Execute(vm.ToggleSharePanelCommand);

            Assert.Contains("публічний", vm.ShareStatusMessage);
        }

        // ---------- Буфер обміну (через IClipboardService) ----------

        [Fact]
        public async Task GenerateCommand_Success_CopiesLinkViaClipboardService()
        {
            _share
                .Setup(s => s.GeneratePrivateRecipeShareLinkAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>()))
                .ReturnsAsync(Result<string>.Success("fourtaste://recipe/5?token=abc"));
            var vm = CreateViewModel();

            Execute(vm.GenerateAndCopyShareLinkCommand);
            await WaitForStatusAsync(vm);

            _clipboard.Verify(c => c.TrySetText("fourtaste://recipe/5?token=abc"), Times.Once);
            Assert.Contains("скопійовано", vm.ShareStatusMessage);
        }

        [Fact]
        public async Task GenerateCommand_ClipboardFails_KeepsLinkAndWarns()
        {
            _clipboard.Setup(c => c.TrySetText(It.IsAny<string>())).Returns(false);
            _share
                .Setup(s => s.GeneratePrivateRecipeShareLinkAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>()))
                .ReturnsAsync(Result<string>.Success("fourtaste://recipe/5?token=abc"));
            var vm = CreateViewModel();

            Execute(vm.GenerateAndCopyShareLinkCommand);
            await WaitForStatusAsync(vm);

            Assert.Equal("fourtaste://recipe/5?token=abc", vm.ShareLink);
            Assert.Contains("Не вдалося скопіювати", vm.ShareStatusMessage);
        }

        private RecipeDetailsViewModel CreateInitializedViewModel(int recipeOwnerId, int? viewerId, bool isAdmin)
        {
            var vm = new RecipeDetailsViewModel(new RecipeScalingService(), _share.Object, _clipboard.Object);
            vm.SetShareContext(RecipeId, viewerId, isAdmin);
            vm.Initialize(
                new Recipe { Id = RecipeId, UserId = recipeOwnerId, Servings = 1 },
                new List<Ingredient>(),
                new Dictionary<int, AppliedSubstitutionDto>());
            return vm;
        }

        [Theory]
        [InlineData(1, 1, false, true)]
        [InlineData(2, 1, false, false)]
        [InlineData(2, 1, true, true)]
        public void CanShare_DependsOnAuthorshipOrAdminRole(int ownerId, int viewerId, bool isAdmin, bool expected)
        {
            var vm = CreateInitializedViewModel(ownerId, viewerId, isAdmin);

            Assert.Equal(expected, vm.CanShare);
            Assert.Equal(expected, CanExecute(vm.ToggleSharePanelCommand));
        }

        [Fact]
        public void CanShare_PublicRecipe_NotOwner_IsTrue()
        {
            var vm = new RecipeDetailsViewModel(new RecipeScalingService(), _share.Object, _clipboard.Object);
            vm.SetShareContext(RecipeId, 1, false);
            vm.Initialize(
                new Recipe { Id = RecipeId, UserId = 2, Servings = 1, IsPublic = true },
                new List<Ingredient>(),
                new Dictionary<int, AppliedSubstitutionDto>());

            Assert.True(vm.CanShare);
            Assert.True(CanExecute(vm.ToggleSharePanelCommand));
        }

        [Fact]
        public void CanShare_AnonymousViewer_IsFalse()
        {
            var vm = CreateInitializedViewModel(recipeOwnerId: 1, viewerId: null, isAdmin: false);

            Assert.False(vm.CanShare);
            Assert.False(CanExecute(vm.ToggleSharePanelCommand));
        }

        [Fact]
        public void CanShare_BecomesFalse_ClosesOpenSharePanel()
        {
            var vm = CreateInitializedViewModel(recipeOwnerId: 1, viewerId: 1, isAdmin: false);
            Execute(vm.ToggleSharePanelCommand);
            Assert.True(vm.IsSharePanelVisible);

            vm.SetShareContext(RecipeId, 99);

            Assert.False(vm.CanShare);
            Assert.False(vm.IsSharePanelVisible);
        }

        [Fact]
        public async Task Generate_RaisesPropertyChanged_ForBoundProperties()
        {
            _share
                .Setup(s => s.GeneratePrivateRecipeShareLinkAsync(It.IsAny<int>(), It.IsAny<int>(), It.IsAny<string>()))
                .ReturnsAsync(Result<string>.Success("fourtaste://recipe/5?token=abc"));
            var vm = CreateViewModel();
            var raised = new List<string?>();
            ((INotifyPropertyChanged)vm).PropertyChanged += (_, e) => raised.Add(e.PropertyName);

            Execute(vm.GenerateAndCopyShareLinkCommand);
            await WaitUntilAsync(() => vm.HasShareLink);

            Assert.Contains(nameof(RecipeDetailsViewModel.ShareLink), raised);
            Assert.Contains(nameof(RecipeDetailsViewModel.HasShareLink), raised);
            Assert.Contains(nameof(RecipeDetailsViewModel.ShareStatusMessage), raised);
        }

        [Fact]
        public void IsSharePanelVisible_RaisesPropertyChanged()
        {
            var vm = CreateViewModel();
            var raised = new List<string?>();
            ((INotifyPropertyChanged)vm).PropertyChanged += (_, e) => raised.Add(e.PropertyName);

            vm.IsSharePanelVisible = true;

            Assert.Contains(nameof(RecipeDetailsViewModel.IsSharePanelVisible), raised);
        }
    }
}