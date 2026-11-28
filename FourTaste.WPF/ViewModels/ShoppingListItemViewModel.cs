using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using FourTaste.ApplicationCore.Entities;

namespace FourTaste.WPF.ViewModels
{
    public sealed class ShoppingListItemViewModel : INotifyPropertyChanged
    {
        public const string UncheckedColor = "#E3D7CB";
        public const string CurrentUserColor = "#8FBF7F";

        private static readonly string[] MemberColors =
        {
            "#7FA7D9",
            "#E0A458",
            "#C38FD1",
            "#E58C8A",
            "#6CC2B8",
            "#D9C35F",
        };

        private readonly int _currentUserId;
        private bool _isChecked;
        private int? _checkedByUserId;
        private string? _checkedByName;

        public ShoppingListItemViewModel(ShoppingListItem item, int currentUserId)
        {
            ArgumentNullException.ThrowIfNull(item);

            Id = item.Id;
            ProductName = item.ProductName;
            Quantity = item.Quantity;
            Unit = item.Unit;
            _currentUserId = currentUserId;
            _isChecked = item.IsChecked;
            _checkedByUserId = item.CheckedByUserId;
            _checkedByName = item.CheckedByName;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public int Id { get; }

        public string ProductName { get; }

        public decimal Quantity { get; }

        public string Unit { get; }

        public bool IsChecked => _isChecked;

        public int? CheckedByUserId => _checkedByUserId;

        public string? CheckedByName => _checkedByName;

        public bool IsMarkedByCurrentUser => _isChecked && _checkedByUserId == _currentUserId;

        public bool IsMarkedByOtherUser => _isChecked && !IsMarkedByCurrentUser;

        public string MarkerColor => GetMarkerColor(_isChecked, _checkedByUserId, _currentUserId);

        public string MarkerText
        {
            get
            {
                if (!_isChecked)
                {
                    return string.Empty;
                }

                return IsMarkedByCurrentUser ? "Купую я" : $"Купує {_checkedByName ?? "учасник"}";
            }
        }

        public static string GetMarkerColor(bool isChecked, int? checkedByUserId, int currentUserId)
        {
            if (!isChecked)
            {
                return UncheckedColor;
            }

            if (checkedByUserId == currentUserId)
            {
                return CurrentUserColor;
            }

            int index = Math.Abs(checkedByUserId ?? 0) % MemberColors.Length;
            return MemberColors[index];
        }

        public bool ApplyMark(ShoppingListItem item)
        {
            ArgumentNullException.ThrowIfNull(item);

            if (_isChecked == item.IsChecked
                && _checkedByUserId == item.CheckedByUserId
                && _checkedByName == item.CheckedByName)
            {
                return false;
            }

            _isChecked = item.IsChecked;
            _checkedByUserId = item.CheckedByUserId;
            _checkedByName = item.CheckedByName;

            OnPropertyChanged(nameof(IsChecked));
            OnPropertyChanged(nameof(CheckedByUserId));
            OnPropertyChanged(nameof(CheckedByName));
            OnPropertyChanged(nameof(IsMarkedByCurrentUser));
            OnPropertyChanged(nameof(IsMarkedByOtherUser));
            OnPropertyChanged(nameof(MarkerColor));
            OnPropertyChanged(nameof(MarkerText));
            return true;
        }

        private void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        }
    }
}
