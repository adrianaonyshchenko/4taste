using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using FourTaste.ApplicationCore.Entities;
using FourTaste.ApplicationCore.Interfaces;
using FourTaste.ApplicationCore.Services;
using Serilog;

namespace FourTaste.WPF.ViewModels
{
    public sealed class ShoppingListViewModel : INotifyPropertyChanged
    {
        private readonly ShoppingListService _shoppingListService;
        private readonly ICurrentUserService _currentUser;
        private readonly int _roomId;

        private ShoppingListItemViewModel? _selectedItem;
        private bool _isBusy;
        private bool _isRefreshing;
        private int _mutationVersion;
        private string? _errorMessage;

        public ShoppingListViewModel(int roomId, ShoppingListService shoppingListService, ICurrentUserService currentUser)
        {
            if (roomId <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(roomId));
            }

            _roomId = roomId;
            _shoppingListService = shoppingListService ?? throw new ArgumentNullException(nameof(shoppingListService));
            _currentUser = currentUser ?? throw new ArgumentNullException(nameof(currentUser));

            Items = new ObservableCollection<ShoppingListItemViewModel>();

            AddItemCommand = new RelayCommand(
                execute: () => _ = AddManualItemAsync(string.Empty, 1m, "шт"),
                canExecute: () => !_isBusy);

            RemoveSelectedItemCommand = new RelayCommand(
                execute: () => _ = RemoveSelectedItemAsync(),
                canExecute: () => !_isBusy && SelectedItem != null);

            GenerateFromMealPlanCommand = new RelayCommand(
                execute: () => _ = GenerateFromMealPlanAsync(),
                canExecute: () => !_isBusy);

            ClearListCommand = new RelayCommand(
                execute: () => _ = ClearListAsync(),
                canExecute: () => !_isBusy && Items.Count > 0);

            ToggleMarkCommand = new ParameterizedRelayCommand<ShoppingListItemViewModel>(
                execute: item => _ = ToggleMarkAsync(item),
                canExecute: CanToggleMark);

            RefreshCommand = new RelayCommand(
                execute: () => _ = RefreshAsync(),
                canExecute: () => !_isBusy);

            Items.CollectionChanged += (_, _) =>
            {
                OnPropertyChanged(nameof(IsEmpty));
                OnPropertyChanged(nameof(MarkedSummary));
                ClearListCommand.RaiseCanExecuteChanged();
                RemoveSelectedItemCommand.RaiseCanExecuteChanged();
            };
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public event Action<string, bool>? NotificationRequested;

        public ObservableCollection<ShoppingListItemViewModel> Items { get; }

        public bool IsEmpty => Items.Count == 0;

        public string MarkedSummary => $"Позначено {Items.Count(i => i.IsChecked)} з {Items.Count}";

        public ShoppingListItemViewModel? SelectedItem
        {
            get => _selectedItem;
            set
            {
                if (Equals(_selectedItem, value))
                {
                    return;
                }

                _selectedItem = value;
                OnPropertyChanged();
                RemoveSelectedItemCommand.RaiseCanExecuteChanged();
                ToggleMarkCommand.RaiseCanExecuteChanged();
            }
        }

        public bool IsBusy
        {
            get => _isBusy;
            private set
            {
                if (_isBusy == value)
                {
                    return;
                }

                _isBusy = value;
                OnPropertyChanged();
                AddItemCommand.RaiseCanExecuteChanged();
                RemoveSelectedItemCommand.RaiseCanExecuteChanged();
                GenerateFromMealPlanCommand.RaiseCanExecuteChanged();
                ClearListCommand.RaiseCanExecuteChanged();
                ToggleMarkCommand.RaiseCanExecuteChanged();
                RefreshCommand.RaiseCanExecuteChanged();
            }
        }

        public string? ErrorMessage
        {
            get => _errorMessage;
            private set
            {
                if (_errorMessage == value)
                {
                    return;
                }

                _errorMessage = value;
                OnPropertyChanged();
            }
        }

        public RelayCommand AddItemCommand { get; }

        public RelayCommand RemoveSelectedItemCommand { get; }

        public RelayCommand GenerateFromMealPlanCommand { get; }

        public RelayCommand ClearListCommand { get; }

        public ParameterizedRelayCommand<ShoppingListItemViewModel> ToggleMarkCommand { get; }

        public RelayCommand RefreshCommand { get; }

        public Task LoadAsync()
        {
            return RunAsync(LoadCoreAsync, "Не вдалося завантажити список покупок.");
        }

        public async Task RefreshAsync()
        {
            if (_isBusy || _isRefreshing)
            {
                return;
            }

            _isRefreshing = true;
            int versionAtStart = _mutationVersion;
            try
            {
                var result = await _shoppingListService.GetByRoomIdAsync(_roomId);
                if (result.IsFailure || _isBusy || versionAtStart != _mutationVersion)
                {
                    return;
                }

                MergeItems(result.Value ?? new List<ShoppingListItem>());
            }
            catch (Exception ex)
            {
                Log.Warning(ex, "Не вдалося оновити список покупок кімнати {RoomId}", _roomId);
            }
            finally
            {
                _isRefreshing = false;
            }
        }

        public async Task ToggleMarkAsync(ShoppingListItemViewModel? item)
        {
            if (item == null || !CanToggleMark(item))
            {
                return;
            }

            bool refreshNeeded = false;
            await RunAsync(
                async () =>
                {
                    string userName = _currentUser.CurrentUser?.Username ?? _currentUser.CurrentUser?.Name ?? string.Empty;
                    var result = await _shoppingListService.ToggleMarkAsync(_roomId, item.Id, _currentUser.UserId, userName);

                    if (result.IsFailure)
                    {
                        ReportFailure(result.Error, "Не вдалося позначити продукт.");
                        refreshNeeded = true;
                        return;
                    }

                    if (result.Value != null)
                    {
                        item.ApplyMark(result.Value);
                        OnPropertyChanged(nameof(MarkedSummary));
                    }
                },
                "Не вдалося позначити продукт.");

            if (refreshNeeded)
            {
                await RefreshAsync();
            }
        }

        public Task AddManualItemAsync(string productName, decimal quantity, string unit)
        {
            return RunAsync(
                async () =>
                {
                    var result = await _shoppingListService.AddManualItemAsync(_roomId, productName, quantity, unit);
                    if (result.IsFailure)
                    {
                        ReportFailure(result.Error, "Не вдалося додати продукт.");
                        return;
                    }

                    if (result.Value != null)
                    {
                        var itemViewModel = new ShoppingListItemViewModel(result.Value, _currentUser.UserId);
                        Items.Add(itemViewModel);
                        SelectedItem = itemViewModel;
                    }
                },
                "Не вдалося додати продукт.");
        }

        public async Task AddManualItemFromInputAsync(string productName, string quantityText, string unit)
        {
            if (string.IsNullOrWhiteSpace(productName))
            {
                NotificationRequested?.Invoke("Введіть назву продукту.", true);
                return;
            }

            decimal quantity = 1m;
            if (!string.IsNullOrWhiteSpace(quantityText))
            {
                string normalized = quantityText.Trim().Replace(',', '.');
                if (!decimal.TryParse(normalized, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal parsed) || parsed <= 0)
                {
                    NotificationRequested?.Invoke("Кількість має бути більшою за 0.", true);
                    return;
                }

                quantity = parsed;
            }

            await AddManualItemAsync(productName, quantity, unit);
        }

        public Task GenerateFromMealPlanAsync()
        {
            return RunAsync(
                async () =>
                {
                    var result = await _shoppingListService.GenerateShoppingListFromMealPlanAsync(_roomId);
                    if (result.IsFailure)
                    {
                        ReportFailure(result.Error, "Помилка генерації списку.");
                        return;
                    }

                    await LoadCoreAsync();

                    NotificationRequested?.Invoke(
                        string.IsNullOrEmpty(result.Value) ? "Список покупок успішно згенеровано зі спільного меню!" : result.Value!,
                        false);
                },
                "Помилка генерації списку.");
        }

        public Task ClearListAsync()
        {
            return RunAsync(
                async () =>
                {
                    var result = await _shoppingListService.ClearListAsync(_roomId);
                    if (result.IsFailure)
                    {
                        ReportFailure(result.Error, "Не вдалося очистити список покупок.");
                        return;
                    }

                    SelectedItem = null;
                    Items.Clear();
                },
                "Не вдалося очистити список покупок.");
        }

        public Task RemoveSelectedItemAsync()
        {
            var itemToRemove = SelectedItem;
            if (itemToRemove == null)
            {
                return Task.CompletedTask;
            }

            return RunAsync(
                async () =>
                {
                    var result = await _shoppingListService.RemoveItemAsync(_roomId, itemToRemove.Id);
                    if (result.IsFailure)
                    {
                        ReportFailure(result.Error, "Не вдалося видалити продукт.");
                        return;
                    }

                    if (Equals(SelectedItem, itemToRemove))
                    {
                        SelectedItem = null;
                    }

                    Items.Remove(itemToRemove);
                },
                "Не вдалося видалити продукт.");
        }

        private async Task LoadCoreAsync()
        {
            var result = await _shoppingListService.GetByRoomIdAsync(_roomId);
            if (result.IsFailure)
            {
                ErrorMessage = result.Error;
                return;
            }

            SelectedItem = null;
            Items.Clear();
            MergeItems(result.Value ?? new List<ShoppingListItem>());
        }

        private async Task RunAsync(Func<Task> operation, string failureMessage)
        {
            _mutationVersion++;
            IsBusy = true;
            ErrorMessage = null;
            try
            {
                await operation();
            }
            catch (Exception ex)
            {
                Log.Error(ex, "Помилка операції зі списком покупок кімнати {RoomId}", _roomId);
                ReportFailure(null, failureMessage);
            }
            finally
            {
                IsBusy = false;
            }
        }

        private void ReportFailure(string? error, string fallback)
        {
            ErrorMessage = error ?? fallback;
            NotificationRequested?.Invoke(error ?? fallback, true);
        }

        private bool CanToggleMark(ShoppingListItemViewModel? item)
        {
            return !_isBusy && item != null && !item.IsMarkedByOtherUser;
        }

        private void MergeItems(IReadOnlyCollection<ShoppingListItem> freshItems)
        {
            var freshById = freshItems.ToDictionary(i => i.Id);

            foreach (var stale in Items.Where(i => !freshById.ContainsKey(i.Id)).ToList())
            {
                if (Equals(SelectedItem, stale))
                {
                    SelectedItem = null;
                }

                Items.Remove(stale);
            }

            var existingIds = Items.Select(i => i.Id).ToHashSet();
            foreach (var existing in Items)
            {
                existing.ApplyMark(freshById[existing.Id]);
            }

            foreach (var fresh in freshItems.Where(i => !existingIds.Contains(i.Id)))
            {
                Items.Add(new ShoppingListItemViewModel(fresh, _currentUser.UserId));
            }

            OnPropertyChanged(nameof(MarkedSummary));
            ToggleMarkCommand.RaiseCanExecuteChanged();
        }

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
