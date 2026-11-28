using System.Collections.Generic;
using System.Threading.Tasks;
using FourTaste.ApplicationCore.Entities;
using FourTaste.ApplicationCore.Interfaces;
using FourTaste.ApplicationCore.Services;
using FourTaste.WPF.ViewModels;
using Moq;
using Serilog;
using Xunit;

namespace FourTaste.Tests
{
    public class ShoppingListMarkTests
    {
        private const int RoomId = 7;
        private const int CurrentUserId = 1;
        private const int OtherUserId = 2;

        private readonly Mock<IShoppingListRepository> _repositoryMock;
        private readonly Mock<ICurrentUserService> _currentUserMock;
        private readonly ShoppingListService _service;

        public ShoppingListMarkTests()
        {
            _repositoryMock = new Mock<IShoppingListRepository>();
            _currentUserMock = new Mock<ICurrentUserService>();
            _currentUserMock.Setup(u => u.UserId).Returns(CurrentUserId);
            _currentUserMock.Setup(u => u.CurrentUser).Returns(new User { ID = CurrentUserId, Username = "Софія" });

            _service = new ShoppingListService(
                _repositoryMock.Object,
                new Mock<IRoomMealPlanRepository>().Object,
                new Mock<ILogger>().Object);
        }

        [Fact]
        public async Task ToggleMarkAsync_UncheckedItem_MarksItemByCurrentUser()
        {
            var item = CreateItem(10);
            _repositoryMock.Setup(r => r.GetByIdAsync(RoomId, item.Id)).ReturnsAsync(item);

            var result = await _service.ToggleMarkAsync(RoomId, item.Id, CurrentUserId, "  Софія ");

            Assert.True(result.IsSuccess);
            Assert.True(result.Value!.IsChecked);
            Assert.Equal(CurrentUserId, result.Value.CheckedByUserId);
            Assert.Equal("Софія", result.Value.CheckedByName);
            _repositoryMock.Verify(
                r => r.UpdateMarkAsync(It.Is<ShoppingListItem>(i => i.Id == item.Id && i.IsChecked && i.CheckedByUserId == CurrentUserId)),
                Times.Once);
        }

        [Fact]
        public async Task ToggleMarkAsync_ItemMarkedBySameUser_RemovesMark()
        {
            var item = CreateItem(10, CurrentUserId, "Софія");
            _repositoryMock.Setup(r => r.GetByIdAsync(RoomId, item.Id)).ReturnsAsync(item);

            var result = await _service.ToggleMarkAsync(RoomId, item.Id, CurrentUserId, "Софія");

            Assert.True(result.IsSuccess);
            Assert.False(result.Value!.IsChecked);
            Assert.Null(result.Value.CheckedByUserId);
            Assert.Null(result.Value.CheckedByName);
            _repositoryMock.Verify(r => r.UpdateMarkAsync(It.Is<ShoppingListItem>(i => !i.IsChecked)), Times.Once);
        }

        [Fact]
        public async Task ToggleMarkAsync_ItemMarkedByOtherUser_ReturnsFailureWithoutUpdate()
        {
            var item = CreateItem(10, OtherUserId, "Андрій");
            _repositoryMock.Setup(r => r.GetByIdAsync(RoomId, item.Id)).ReturnsAsync(item);

            var result = await _service.ToggleMarkAsync(RoomId, item.Id, CurrentUserId, "Софія");

            Assert.True(result.IsFailure);
            Assert.Equal("Цей продукт уже купує Андрій.", result.Error);
            _repositoryMock.Verify(r => r.UpdateMarkAsync(It.IsAny<ShoppingListItem>()), Times.Never);
        }

        [Fact]
        public async Task ToggleMarkAsync_ItemNotFound_ReturnsFailure()
        {
            _repositoryMock.Setup(r => r.GetByIdAsync(RoomId, 99)).ReturnsAsync((ShoppingListItem?)null);

            var result = await _service.ToggleMarkAsync(RoomId, 99, CurrentUserId, "Софія");

            Assert.True(result.IsFailure);
            Assert.Equal("Продукт не знайдено. Можливо, його вже видалили.", result.Error);
            _repositoryMock.Verify(r => r.UpdateMarkAsync(It.IsAny<ShoppingListItem>()), Times.Never);
        }

        [Theory]
        [InlineData(0, 10, CurrentUserId, "Некоректний ідентифікатор продукту або кімнати.")]
        [InlineData(RoomId, 0, CurrentUserId, "Некоректний ідентифікатор продукту або кімнати.")]
        [InlineData(RoomId, 10, 0, "Увійдіть у систему, щоб позначати продукти.")]
        public async Task ToggleMarkAsync_InvalidArguments_ReturnsFailureWithoutRepositoryCalls(int roomId, int itemId, int userId, string expectedError)
        {
            var result = await _service.ToggleMarkAsync(roomId, itemId, userId, "Софія");

            Assert.True(result.IsFailure);
            Assert.Equal(expectedError, result.Error);
            _repositoryMock.Verify(r => r.GetByIdAsync(It.IsAny<int>(), It.IsAny<int>()), Times.Never);
            _repositoryMock.Verify(r => r.UpdateMarkAsync(It.IsAny<ShoppingListItem>()), Times.Never);
        }

        [Fact]
        public void ItemViewModel_MarkerColor_DependsOnWhoMarkedItem()
        {
            var notMarked = new ShoppingListItemViewModel(CreateItem(1), CurrentUserId);
            var mine = new ShoppingListItemViewModel(CreateItem(2, CurrentUserId, "Софія"), CurrentUserId);
            var others = new ShoppingListItemViewModel(CreateItem(3, OtherUserId, "Андрій"), CurrentUserId);

            Assert.Equal(ShoppingListItemViewModel.UncheckedColor, notMarked.MarkerColor);
            Assert.Equal(ShoppingListItemViewModel.CurrentUserColor, mine.MarkerColor);
            Assert.NotEqual(ShoppingListItemViewModel.UncheckedColor, others.MarkerColor);
            Assert.NotEqual(ShoppingListItemViewModel.CurrentUserColor, others.MarkerColor);
            Assert.Equal("Купую я", mine.MarkerText);
            Assert.Equal("Купує Андрій", others.MarkerText);
            Assert.True(others.IsMarkedByOtherUser);
        }

        [Fact]
        public void ItemViewModel_ApplyMark_RaisesPropertyChangedForMarkerColor()
        {
            var itemViewModel = new ShoppingListItemViewModel(CreateItem(1), CurrentUserId);
            var changed = new List<string?>();
            itemViewModel.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

            bool applied = itemViewModel.ApplyMark(CreateItem(1, CurrentUserId, "Софія"));

            Assert.True(applied);
            Assert.Contains(nameof(ShoppingListItemViewModel.IsChecked), changed);
            Assert.Contains(nameof(ShoppingListItemViewModel.MarkerColor), changed);
            Assert.Contains(nameof(ShoppingListItemViewModel.MarkerText), changed);
        }

        [Fact]
        public void ItemViewModel_ApplySameMark_DoesNotRaisePropertyChanged()
        {
            var itemViewModel = new ShoppingListItemViewModel(CreateItem(1, OtherUserId, "Андрій"), CurrentUserId);
            int raised = 0;
            itemViewModel.PropertyChanged += (_, _) => raised++;

            bool applied = itemViewModel.ApplyMark(CreateItem(1, OtherUserId, "Андрій"));

            Assert.False(applied);
            Assert.Equal(0, raised);
        }

        [Fact]
        public async Task ViewModel_ToggleMarkCommand_MarksItemAndUpdatesSummary()
        {
            var item = CreateItem(10);
            _repositoryMock.Setup(r => r.GetByRoomIdAsync(RoomId)).ReturnsAsync(new List<ShoppingListItem> { CreateItem(10) });
            _repositoryMock.Setup(r => r.GetByIdAsync(RoomId, item.Id)).ReturnsAsync(item);

            var viewModel = CreateViewModel();
            await viewModel.LoadAsync();
            var itemViewModel = viewModel.Items[0];

            Assert.True(viewModel.ToggleMarkCommand.CanExecute(itemViewModel));
            Assert.Equal("Позначено 0 з 1", viewModel.MarkedSummary);

            await viewModel.ToggleMarkAsync(itemViewModel);

            Assert.True(itemViewModel.IsMarkedByCurrentUser);
            Assert.Equal(ShoppingListItemViewModel.CurrentUserColor, itemViewModel.MarkerColor);
            Assert.Equal("Позначено 1 з 1", viewModel.MarkedSummary);
            Assert.False(viewModel.IsBusy);
            _repositoryMock.Verify(r => r.UpdateMarkAsync(It.IsAny<ShoppingListItem>()), Times.Once);
        }

        [Fact]
        public async Task ViewModel_ToggleMarkCommand_CannotExecuteForItemMarkedByOtherUser()
        {
            _repositoryMock.Setup(r => r.GetByRoomIdAsync(RoomId))
                .ReturnsAsync(new List<ShoppingListItem> { CreateItem(10, OtherUserId, "Андрій") });

            var viewModel = CreateViewModel();
            await viewModel.LoadAsync();

            Assert.False(viewModel.ToggleMarkCommand.CanExecute(viewModel.Items[0]));
            Assert.False(viewModel.ToggleMarkCommand.CanExecute(null));
        }

        [Fact]
        public async Task ViewModel_ToggleMarkFailure_RaisesErrorNotification()
        {
            var item = CreateItem(10);
            _repositoryMock.SetupSequence(r => r.GetByRoomIdAsync(RoomId))
                .ReturnsAsync(new List<ShoppingListItem> { CreateItem(10) })
                .ReturnsAsync(new List<ShoppingListItem> { CreateItem(10, OtherUserId, "Андрій") });
            _repositoryMock.Setup(r => r.GetByIdAsync(RoomId, item.Id)).ReturnsAsync(CreateItem(10, OtherUserId, "Андрій"));

            var viewModel = CreateViewModel();
            await viewModel.LoadAsync();
            string? notification = null;
            bool isError = false;
            viewModel.NotificationRequested += (message, error) =>
            {
                notification = message;
                isError = error;
            };

            await viewModel.ToggleMarkAsync(viewModel.Items[0]);

            Assert.True(isError);
            Assert.Equal("Цей продукт уже купує Андрій.", notification);
            Assert.Equal("Цей продукт уже купує Андрій.", viewModel.ErrorMessage);
            Assert.True(viewModel.Items[0].IsMarkedByOtherUser);
        }

        [Fact]
        public async Task ViewModel_RefreshAsync_AppliesChangesFromOtherMembersAndKeepsSelection()
        {
            _repositoryMock.SetupSequence(r => r.GetByRoomIdAsync(RoomId))
                .ReturnsAsync(new List<ShoppingListItem> { CreateItem(10), CreateItem(11) })
                .ReturnsAsync(new List<ShoppingListItem> { CreateItem(10, OtherUserId, "Андрій"), CreateItem(12) });

            var viewModel = CreateViewModel();
            await viewModel.LoadAsync();
            var firstItem = viewModel.Items[0];
            viewModel.SelectedItem = firstItem;
            var colorChanges = 0;
            firstItem.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(ShoppingListItemViewModel.MarkerColor))
                {
                    colorChanges++;
                }
            };

            await viewModel.RefreshAsync();

            Assert.Same(firstItem, viewModel.Items[0]);
            Assert.Same(firstItem, viewModel.SelectedItem);
            Assert.Equal(1, colorChanges);
            Assert.Equal("Купує Андрій", firstItem.MarkerText);
            Assert.Equal(new[] { 10, 12 }, new[] { viewModel.Items[0].Id, viewModel.Items[1].Id });
            Assert.Equal("Позначено 1 з 2", viewModel.MarkedSummary);
        }

        private static ShoppingListItem CreateItem(int id, int? checkedBy = null, string? checkedByName = null)
        {
            return new ShoppingListItem
            {
                Id = id,
                RoomId = RoomId,
                ProductName = $"Продукт {id}",
                Quantity = 1m,
                Unit = "шт",
                IsChecked = checkedBy.HasValue,
                CheckedByUserId = checkedBy,
                CheckedByName = checkedByName,
            };
        }

        private ShoppingListViewModel CreateViewModel()
        {
            return new ShoppingListViewModel(RoomId, _service, _currentUserMock.Object);
        }
    }
}
