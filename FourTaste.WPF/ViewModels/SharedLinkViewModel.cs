using FourTaste.ApplicationCore.Interfaces;
using FourTaste.ApplicationCore.Services;
using FourTaste.WPF.Services;
using Serilog;
using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace FourTaste.WPF.ViewModels
{
    public sealed class SharedLinkViewModel : INotifyPropertyChanged
    {
        private static readonly Regex CompleteTokenRegex = new (
            @"token=[0-9a-fA-F]{32}(?![0-9a-fA-F])",
            RegexOptions.Compiled);

        private readonly IRecipeShareService? _shareService;
        private readonly IClipboardService _clipboard;
        private readonly Func<int?> _viewerUserIdProvider;

        private string _linkText = string.Empty;
        private string _statusMessage = string.Empty;
        private bool _isBusy;

        public SharedLinkViewModel(
            IRecipeShareService? shareService,
            IClipboardService clipboardService,
            Func<int?> viewerUserIdProvider)
        {
            _shareService = shareService;
            _clipboard = clipboardService ?? throw new ArgumentNullException(nameof(clipboardService));
            _viewerUserIdProvider = viewerUserIdProvider ?? throw new ArgumentNullException(nameof(viewerUserIdProvider));

            OpenByLinkCommand = new RelayCommand(
                execute: () => _ = OpenAsync(),
                canExecute: () => !_isBusy);
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public event Action<int, string>? RecipeResolved;

        public RelayCommand OpenByLinkCommand { get; }

        public string LinkText
        {
            get => _linkText;
            set
            {
                string newValue = value ?? string.Empty;
                if (_linkText == newValue)
                {
                    return;
                }

                _linkText = newValue;
                OnPropertyChanged();
                StatusMessage = string.Empty;

                if (CompleteTokenRegex.IsMatch(newValue) && OpenByLinkCommand.CanExecute(null))
                {
                    OpenByLinkCommand.Execute(null);
                }
            }
        }

        public string StatusMessage
        {
            get => _statusMessage;
            private set
            {
                if (_statusMessage == value)
                {
                    return;
                }

                _statusMessage = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasStatusMessage));
            }
        }

        public bool HasStatusMessage => !string.IsNullOrWhiteSpace(StatusMessage);

        public static bool LooksLikeShareLink(string? input)
        {
            if (string.IsNullOrWhiteSpace(input))
            {
                return false;
            }

            string trimmed = input.Trim();
            return trimmed.StartsWith("fourtaste://", StringComparison.OrdinalIgnoreCase) ||
                   trimmed.Contains("token=", StringComparison.OrdinalIgnoreCase);
        }

        private async Task OpenAsync()
        {
            if (_shareService is null)
            {
                StatusMessage = "Сервіс посилань недоступний.";
                return;
            }

            string link = LinkText.Trim();

            if (string.IsNullOrWhiteSpace(link) &&
                _clipboard.TryGetText(out string clipboardText) &&
                LooksLikeShareLink(clipboardText))
            {
                link = clipboardText.Trim();
            }

            if (string.IsNullOrWhiteSpace(link))
            {
                StatusMessage = "Вставте посилання на рецепт у рядок пошуку або скопіюйте його в буфер обміну.";
                return;
            }

            _isBusy = true;
            OpenByLinkCommand.RaiseCanExecuteChanged();
            StatusMessage = "Перевіряємо посилання...";

            int? resolvedRecipeId = null;

            try
            {
                var result = await _shareService.ResolveSharedRecipeLinkAsync(link, _viewerUserIdProvider());

                if (result.IsFailure || result.Value is null)
                {
                    StatusMessage = result.Error ?? "Не вдалося відкрити рецепт за посиланням.";
                }
                else
                {
                    StatusMessage = string.Empty;
                    resolvedRecipeId = result.Value.Recipe.Id;
                }
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Помилка відкриття рецепта за посиланням");
                StatusMessage = "Не вдалося відкрити рецепт. Перевірте підключення до мережі.";
            }
            finally
            {
                _isBusy = false;
                OpenByLinkCommand.RaiseCanExecuteChanged();
            }

            if (resolvedRecipeId.HasValue)
            {
                RecipeResolved?.Invoke(resolvedRecipeId.Value, link);
            }
        }

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}