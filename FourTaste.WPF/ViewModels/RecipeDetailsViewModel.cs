using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using FourTaste.ApplicationCore.Entities;
using FourTaste.ApplicationCore.Interfaces;
using FourTaste.ApplicationCore.Models;
using FourTaste.ApplicationCore.Services;
using FourTaste.WPF.Services;
using FourTaste.WPF.ViewModels;
using Serilog;

namespace FourTaste.WPF.ViewModels
{
    public sealed class RecipeDetailsViewModel : INotifyPropertyChanged
    {
        public const int MinServings = 1;
        public const int MaxServings = 50;

        private readonly IRecipeScalingService _scalingService;
        private readonly IRecipeShareService? _shareService;
        private readonly IClipboardService _clipboard;

        private int _recipeId;
        private int? _currentUserId;
        private bool _isAdmin;
        private int _recipeOwnerId;
        private bool _isCurrentRecipePublic;
        private int _baseServings = 1;
        private int _targetServings = 1;
        private List<Ingredient> _rawIngredients = new ();
        private HashSet<int> _conflictingIds = new ();
        private Dictionary<int, AppliedSubstitutionDto> _activeSubstitutions = new ();

        private bool _isSharePanelVisible;
        private string _shareLink = string.Empty;
        private string _shareStatusMessage = string.Empty;
        private bool _isGeneratingShareLink;

        public RecipeDetailsViewModel(
            IRecipeScalingService scalingService,
            IRecipeShareService? shareService,
            IClipboardService clipboardService)
        {
            _scalingService = scalingService ?? throw new ArgumentNullException(nameof(scalingService));
            _shareService = shareService;
            _clipboard = clipboardService ?? throw new ArgumentNullException(nameof(clipboardService));

            IncreaseServingsCommand = new RelayCommand(
                execute: () => TargetServings++,
                canExecute: () => TargetServings < MaxServings);

            DecreaseServingsCommand = new RelayCommand(
                execute: () => TargetServings--,
                canExecute: () => TargetServings > MinServings);

            ResetServingsCommand = new RelayCommand(
                execute: () => TargetServings = _baseServings,
                canExecute: () => TargetServings != _baseServings);

            ToggleSharePanelCommand = new RelayCommand(
                execute: ToggleSharePanel,
                canExecute: () => CanShare);

            GenerateAndCopyShareLinkCommand = new RelayCommand(
                execute: () => _ = GenerateAndCopyShareLinkAsync(),
                canExecute: () => !_isGeneratingShareLink);

            CopyExistingShareLinkCommand = new RelayCommand(
                execute: () => CopyLinkToClipboard(ShareLink),
                canExecute: () => HasShareLink);
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public ObservableCollection<RecipeIngredientDisplayModel> Ingredients { get; } = new ();

        public RelayCommand IncreaseServingsCommand { get; }

        public RelayCommand DecreaseServingsCommand { get; }

        public RelayCommand ResetServingsCommand { get; }

        public RelayCommand ToggleSharePanelCommand { get; }

        public RelayCommand GenerateAndCopyShareLinkCommand { get; }

        public RelayCommand CopyExistingShareLinkCommand { get; }

        public int BaseServings
        {
            get => _baseServings;
            private set
            {
                if (_baseServings == value)
                {
                    return;
                }

                _baseServings = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ResetButtonText));
                OnPropertyChanged(nameof(CanResetServings));
                ResetServingsCommand.RaiseCanExecuteChanged();
            }
        }

        public int TargetServings
        {
            get => _targetServings;
            set
            {
                int clamped = Math.Clamp(value, MinServings, MaxServings);
                if (_targetServings == clamped)
                {
                    return;
                }

                _targetServings = clamped;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ServingsWord));
                OnPropertyChanged(nameof(CanResetServings));

                IncreaseServingsCommand.RaiseCanExecuteChanged();
                DecreaseServingsCommand.RaiseCanExecuteChanged();
                ResetServingsCommand.RaiseCanExecuteChanged();

                RebuildScaledIngredients();
            }
        }

        public string ServingsWord => FormatServingsWord(_targetServings);

        public string ResetButtonText => $"Скинути до {_baseServings}";

        public bool CanResetServings => _targetServings != _baseServings;

        public bool CanShare =>
            _currentUserId.HasValue &&
            _currentUserId.Value > 0 &&
            _recipeId > 0 &&
            (_isAdmin || _isCurrentRecipePublic || _recipeOwnerId == 0 || _currentUserId.Value == _recipeOwnerId);

        public bool IsSharePanelVisible
        {
            get => _isSharePanelVisible;
            set
            {
                if (_isSharePanelVisible == value)
                {
                    return;
                }

                _isSharePanelVisible = value;
                OnPropertyChanged();
            }
        }

        public string ShareLink
        {
            get => _shareLink;
            private set
            {
                if (_shareLink == value)
                {
                    return;
                }

                _shareLink = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasShareLink));
                CopyExistingShareLinkCommand.RaiseCanExecuteChanged();
            }
        }

        public bool HasShareLink => !string.IsNullOrWhiteSpace(ShareLink);

        public string ShareStatusMessage
        {
            get => _shareStatusMessage;
            private set
            {
                if (_shareStatusMessage == value)
                {
                    return;
                }

                _shareStatusMessage = value;
                OnPropertyChanged();
            }
        }

        public void SetShareContext(int recipeId, int? currentUserId, bool isAdmin = false)
        {
            _recipeId = recipeId;
            _currentUserId = currentUserId;
            _isAdmin = isAdmin;
            UpdateCanShare();
        }

        public void Initialize(
            Recipe recipe,
            IEnumerable<Ingredient> conflictingIngredients,
            IReadOnlyDictionary<int, AppliedSubstitutionDto> activeSubstitutions)
        {
            _recipeId = recipe.Id;
            _recipeOwnerId = recipe.UserId;
            _isCurrentRecipePublic = recipe.IsPublic;
            _rawIngredients = recipe.Ingredients.ToList();
            _conflictingIds = new HashSet<int>(conflictingIngredients.Select(i => i.Id));
            _activeSubstitutions = new Dictionary<int, AppliedSubstitutionDto>(activeSubstitutions);

            int initialServings = recipe.Servings > 0 ? Math.Clamp(recipe.Servings, MinServings, MaxServings) : 1;
            BaseServings = initialServings;
            _targetServings = initialServings;

            OnPropertyChanged(nameof(TargetServings));
            OnPropertyChanged(nameof(ServingsWord));
            OnPropertyChanged(nameof(ResetButtonText));
            OnPropertyChanged(nameof(CanResetServings));

            IncreaseServingsCommand.RaiseCanExecuteChanged();
            DecreaseServingsCommand.RaiseCanExecuteChanged();
            ResetServingsCommand.RaiseCanExecuteChanged();

            UpdateCanShare();
            RebuildScaledIngredients();
        }

        public void UpdateSubstitutions(IReadOnlyDictionary<int, AppliedSubstitutionDto> activeSubstitutions)
        {
            _activeSubstitutions = new Dictionary<int, AppliedSubstitutionDto>(activeSubstitutions);
            RebuildScaledIngredients();
        }

        private static string FormatServingsWord(int count)
        {
            int mod10 = count % 10;
            int mod100 = count % 100;
            if (mod10 == 1 && mod100 != 11)
            {
                return "порція";
            }

            if (mod10 >= 2 && mod10 <= 4 && (mod100 < 10 || mod100 >= 20))
            {
                return "порції";
            }

            return "порцій";
        }

        private void UpdateCanShare()
        {
            OnPropertyChanged(nameof(CanShare));
            ToggleSharePanelCommand.RaiseCanExecuteChanged();

            if (!CanShare)
            {
                IsSharePanelVisible = false;
            }
        }

        private void ToggleSharePanel()
        {
            IsSharePanelVisible = !IsSharePanelVisible;

            if (IsSharePanelVisible && string.IsNullOrWhiteSpace(ShareStatusMessage) && _isCurrentRecipePublic)
            {
                ShareStatusMessage = "Рецепт публічний, але можна згенерувати приватне посилання без публікації в каталозі.";
            }
        }

        private async Task GenerateAndCopyShareLinkAsync()
        {
            if (_shareService is null)
            {
                ShareStatusMessage = "Сервіс посилань недоступний.";
                return;
            }

            if (_recipeId <= 0)
            {
                ShareStatusMessage = "Некоректний ідентифікатор рецепта.";
                return;
            }

            if (!_currentUserId.HasValue || _currentUserId.Value <= 0)
            {
                ShareStatusMessage = "Увійдіть у свій акаунт, щоб створити посилання.";
                return;
            }

            _isGeneratingShareLink = true;
            GenerateAndCopyShareLinkCommand.RaiseCanExecuteChanged();
            ShareStatusMessage = "Генеруємо посилання...";

            try
            {
                var result = await _shareService.GeneratePrivateRecipeShareLinkAsync(
                    _recipeId,
                    _currentUserId.Value,
                    string.Empty);

                if (result.IsFailure || string.IsNullOrWhiteSpace(result.Value))
                {
                    ShareStatusMessage = result.Error ?? "Не вдалося згенерувати посилання.";
                    return;
                }

                ShareLink = result.Value;
                CopyLinkToClipboard(ShareLink);
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Помилка генерації посилання для рецепта {RecipeId}", _recipeId);
                ShareStatusMessage = "Не вдалося згенерувати посилання. Перевірте підключення до мережі.";
            }
            finally
            {
                _isGeneratingShareLink = false;
                GenerateAndCopyShareLinkCommand.RaiseCanExecuteChanged();
            }
        }

        private void CopyLinkToClipboard(string link)
        {
            if (string.IsNullOrWhiteSpace(link))
            {
                return;
            }

            ShareStatusMessage = _clipboard.TrySetText(link)
                ? "Посилання скопійовано в буфер обміну."
                : "Не вдалося скопіювати посилання в буфер обміну.";
        }

        private void RebuildScaledIngredients()
        {
            Ingredients.Clear();

            foreach (var ing in _rawIngredients)
            {
                bool isSubstituted = _activeSubstitutions.TryGetValue(ing.Id, out var sub);
                bool isAllergen = !isSubstituted && _conflictingIds.Contains(ing.Id);

                var (cleanName, effectiveAmount) = AllergyMatcher.ExtractCleanNameAndAmount(ing.Name, ing.Amount);

                string baseDisplayAmount = isSubstituted ? sub!.CalculatedAmount : effectiveAmount;

                var scaledDisplayResult = _scalingService.ScaleAmount(baseDisplayAmount, _baseServings, _targetServings);
                var scaledOriginalResult = _scalingService.ScaleAmount(effectiveAmount, _baseServings, _targetServings);

                Ingredients.Add(new RecipeIngredientDisplayModel
                {
                    Id = ing.Id,
                    Name = isSubstituted ? sub!.SubstituteIngredientName : cleanName,
                    Amount = scaledDisplayResult.IsSuccess ? scaledDisplayResult.Value! : baseDisplayAmount,
                    IsAllergen = isAllergen,
                    IsSubstituted = isSubstituted,
                    OriginalName = cleanName,
                    OriginalAmount = scaledOriginalResult.IsSuccess ? scaledOriginalResult.Value! : effectiveAmount,
                    SubstituteNote = isSubstituted ? sub!.Note : null,
                });
            }
        }

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}