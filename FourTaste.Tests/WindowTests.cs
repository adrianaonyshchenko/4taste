using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using FourTaste.ApplicationCore.Interfaces;
using FourTaste.ApplicationCore.Services;
using FourTaste.WPF;
using Moq;
using Xunit;

namespace FourTaste.Tests
{
    public class WindowTests
    {
        private static void EnsureApplicationResources()
        {
            if (Application.Current == null)
            {
                new Application();
            }

            if (Application.Current!.Resources.MergedDictionaries.Count == 0)
            {
                string[] dictionaries =
                {
                    "Styles/Colors.xaml",
                    "Styles/Metrics.xaml",
                    "Styles/Typography.xaml",
                    "Styles/Buttons.xaml",
                    "Styles/Containers.xaml",
                    "Styles/Inputs.xaml",
                    "Styles/CardsAndLists.xaml",
                    "Styles/WindowsAndDialogs.xaml",
                    "Styles/Lists.xaml"
                };

                foreach (var path in dictionaries)
                {
                    var uri = new Uri($"pack://application:,,,/FourTaste.WPF;component/{path}", UriKind.Absolute);
                    Application.Current.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = uri });
                }
            }
        }

        [Fact]
        public void CookingHistoryWindow_InitializesWithEmptyItems()
        {
            Exception? exception = null;
            int itemsCount = -1;

            var thread = new Thread(() =>
            {
                try
                {
                    var mockMealPlan = new Mock<MealPlanService>(MockBehavior.Loose, null, null);
                    var mockRecipe = new Mock<IRecipeService>();
                    var window = new CookingHistoryWindow(mockMealPlan.Object, mockRecipe.Object);
                    var listBox = window.FindName("CookingHistoryListBox") as ListBox;
                    itemsCount = listBox?.Items.Count ?? -1;
                }
                catch (Exception ex)
                {
                    exception = ex;
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            Assert.Null(exception);
            Assert.Equal(0, itemsCount);
        }

        [Fact]
        public void FridgeWindow_InitializesSuccessfully()
        {
            Exception? exception = null;

            var thread = new Thread(() =>
            {
                try
                {
                    EnsureApplicationResources();
                    var fridge = new Mock<IFridgeService>();
                    fridge.Setup(f => f.GetUserFridgeAsync(It.IsAny<int>()))
                        .ReturnsAsync(FourTaste.ApplicationCore.Results.Result<System.Collections.Generic.List<FourTaste.ApplicationCore.Entities.UserFridgeItem>>.Success(new()));
                    fridge.Setup(f => f.GetShoppingListAsync(It.IsAny<int>()))
                        .ReturnsAsync(FourTaste.ApplicationCore.Results.Result<System.Collections.Generic.List<FourTaste.ApplicationCore.Entities.UserShoppingItem>>.Success(new()));
                    var window = new FridgeWindow(fridge.Object, 1);
                    Assert.NotNull(window);
                }
                catch (Exception ex)
                {
                    exception = ex;
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            Assert.True(exception == null, exception?.ToString());
        }

        [Fact]
        public void PublicRecipesWindow_InitializesSuccessfully()
        {
            Exception? exception = null;

            var thread = new Thread(() =>
            {
                try
                {
                    var mockRecipe = new Mock<IRecipeService>();
                    var window = new PublicRecipesWindow(mockRecipe.Object);
                    Assert.NotNull(window);

                    var itemsControl = window.FindName("UserRoomsItemsControl") as ItemsControl;
                    Assert.NotNull(itemsControl);
                }
                catch (Exception ex)
                {
                    exception = ex;
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            Assert.Null(exception);
        }

        [Fact]
        public void RecipeDetailsWindow_InitializesSuccessfully()
        {
            Exception? exception = null;
            bool substitutePanelFound = false;
            bool findButtonFound = false;

            var thread = new Thread(() =>
            {
                try
                {
                    var mockRecipe = new Mock<IRecipeService>();
                    var mockAllergy = new Mock<IAllergyService>();
                    var mockSubstitute = new Mock<ISubstituteService>();
                    var window = new RecipeDetailsWindow(mockRecipe.Object, mockAllergy.Object, mockSubstitute.Object, 1);
                    Assert.NotNull(window);

                    var panel = window.FindName("SubstitutePanel") as FrameworkElement;
                    substitutePanelFound = panel != null;

                    var button = window.FindName("FindSubstituteButton") as Button;
                    findButtonFound = button != null;
                }
                catch (Exception ex)
                {
                    exception = ex;
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            Assert.Null(exception);
            Assert.True(substitutePanelFound);
            Assert.True(findButtonFound);
        }

        [Fact]
        public void CreateRoomWindow_InitializesSuccessfully()
        {
            Exception? exception = null;
            bool createButtonFound = false;
            bool joinButtonFound = false;
            bool cancelButtonFound = false;

            var thread = new Thread(() =>
            {
                try
                {
                    EnsureApplicationResources();
                    var mockRoom = new Mock<IRoomService>();
                    var window = new CreateRoomWindow(mockRoom.Object);
                    Assert.NotNull(window);

                    var createBtn = window.FindName("CreateButton") as Button;
                    createButtonFound = createBtn != null;

                    var joinBtn = window.FindName("JoinButton") as Button;
                    joinButtonFound = joinBtn != null;

                    var cancelBtn = window.FindName("CancelButton") as Button;
                    cancelButtonFound = cancelBtn != null;
                }
                catch (Exception ex)
                {
                    exception = ex;
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            Assert.Null(exception);
            Assert.True(createButtonFound);
            Assert.True(joinButtonFound);
            Assert.True(cancelButtonFound);
        }

        [Fact]
        public void RoomCreatedDialog_InitializesSuccessfully()
        {
            Exception? exception = null;
            bool copyButtonFound = false;
            bool okButtonFound = false;

            var thread = new Thread(() =>
            {
                try
                {
                    var dialog = new RoomCreatedDialog("Тестова", "XYZ123");
                    Assert.NotNull(dialog);

                    var copyBtn = dialog.FindName("CopyButton") as Button;
                    copyButtonFound = copyBtn != null;

                    var okBtn = dialog.FindName("OkButton") as Button;
                    okButtonFound = okBtn != null;
                }
                catch (Exception ex)
                {
                    exception = ex;
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            Assert.Null(exception);
            Assert.True(copyButtonFound);
            Assert.True(okButtonFound);
        }

        [Fact]
        public void RoomDetailsWindow_InitializesSuccessfully()
        {
            Exception? exception = null;
            bool roomCodeButtonFound = false;
            bool exitButtonFound = false;

            var thread = new Thread(() =>
            {
                try
                {
                    EnsureApplicationResources();
                    var mockRoom = new Mock<IRoomService>();
                    var mockMealPlan = new Mock<IRoomMealPlanService>();
                    var mockRecipe = new Mock<IRecipeService>();
                    var mockShoppingRepo = new Mock<IShoppingListRepository>();
                    var mockRoomMealPlanRepo = new Mock<IRoomMealPlanRepository>();
                    var mockLogger = new Mock<Serilog.ILogger>();

                    var shoppingService = new ShoppingListService(
                        mockShoppingRepo.Object,
                        mockRoomMealPlanRepo.Object,
                        mockLogger.Object);

                    var roomDto = new FourTaste.ApplicationCore.Models.RoomDto
                    {
                        Id = 1,
                        Name = "Моя кімната",
                        OwnerId = 10,
                        InviteCode = "K7W92X"
                    };

                    var window = new RoomDetailsWindow(
                        roomDto,
                        mockRoom.Object,
                        mockMealPlan.Object,
                        mockRecipe.Object,
                        shoppingService);
                    Assert.NotNull(window);

                    var codeBtn = window.FindName("RoomCodeButton") as Button;
                    roomCodeButtonFound = codeBtn != null;

                    var exitBtn = window.FindName("ExitButton") as Button;
                    exitButtonFound = exitBtn != null;
                }
                catch (Exception ex)
                {
                    exception = ex;
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            Assert.Null(exception);
            Assert.True(roomCodeButtonFound);
            Assert.True(exitButtonFound);
        }

        [Fact]
        public void UserProfileWindow_InitializesSuccessfully()
        {
            Exception? exception = null;
            bool homeButtonFound = false;

            var thread = new Thread(() =>
            {
                try
                {
                    EnsureApplicationResources();
                    var mockUserRepo = new Mock<IUserRepository>();
                    var mockLogger = new Mock<Serilog.ILogger>();
                    var mockMealRepo = new Mock<IMealPlanRepository>();
                    var mockRecipeRepo = new Mock<IRecipeRepository>();

                    var mockMealPlan = new Mock<MealPlanService>(MockBehavior.Loose, mockMealRepo.Object, mockLogger.Object);
                    var mockSession = new Mock<ICurrentUserSession>();
                    var mockAuth = new Mock<AuthService>(MockBehavior.Loose, mockUserRepo.Object, mockSession.Object, mockLogger.Object);
                    var mockAllergy = new Mock<IAllergyService>();
                    var mockUser = new Mock<UserService>(MockBehavior.Loose, mockUserRepo.Object, mockLogger.Object);
                    var mockRecipe = new Mock<IRecipeService>();
                    var mockFridge = new Mock<IFridgeService>();

                    var window = new UserProfileWindow(
                        mockMealPlan.Object,
                        mockAuth.Object,
                        mockAllergy.Object,
                        mockUser.Object,
                        mockRecipe.Object,
                        mockFridge.Object);
                    Assert.NotNull(window);

                    var homeBtn = window.FindName("HomeButton") as Button;
                    homeButtonFound = homeBtn != null;
                }
                catch (Exception ex)
                {
                    exception = ex;
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            Assert.Null(exception);
            Assert.True(homeButtonFound);
        }

        [Fact]
        public void AdminHomeWindow_InitializesSuccessfully()
        {
            Exception? exception = null;
            bool itemsControlFound = false;
            int filtersFound = 0;

            var thread = new Thread(() =>
            {
                try
                {
                    var window = new AdminHomeWindow(new Mock<IAdminService>().Object, new Mock<IRecipeService>().Object);
                    itemsControlFound = window.FindName("UsersItemsControl") is ItemsControl;
                    foreach (var name in new[] { "FilterAllRadio", "FilterNameRadio", "FilterUsernameRadio", "FilterEmailRadio" })
                    {
                        filtersFound += window.FindName(name) is RadioButton ? 1 : 0;
                    }
                }
                catch (Exception ex)
                {
                    exception = ex;
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            Assert.Null(exception);
            Assert.True(itemsControlFound);
            Assert.Equal(4, filtersFound);
        }

        [Fact]
        public void AdminProfileWindow_InitializesSuccessfully()
        {
            Exception? exception = null;
            bool buttonsFound = false;

            var thread = new Thread(() =>
            {
                try
                {
                    var userRepo = new Mock<IUserRepository>();
                    var userService = new UserService(userRepo.Object, new Mock<Serilog.ILogger>().Object);
                    var window = new AdminProfileWindow(new Mock<IAuthService>().Object, userService);
                    buttonsFound = window.FindName("EditDataButton") is Button
                        && window.FindName("DeleteProfileButton") is Button
                        && window.FindName("LogoutButton") is Button
                        && window.FindName("HomeButton") is Button;
                }
                catch (Exception ex)
                {
                    exception = ex;
                }
            });

            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();

            Assert.Null(exception);
            Assert.True(buttonsFound);
        }
    }
}
