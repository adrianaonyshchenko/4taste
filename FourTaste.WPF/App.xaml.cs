using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using FourTaste.ApplicationCore.Entities;
using FourTaste.ApplicationCore.Interfaces;
using FourTaste.ApplicationCore.Services;
using FourTaste.Infrastructure.Data;
using FourTaste.Infrastructure.Repositories;
using FourTaste.WPF.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog;

namespace FourTaste.WPF
{
    public partial class App : Application
    {
        private static readonly ICurrentUserService AnonymousUser = new CurrentUserService();
        private static readonly object ErrorDialogLock = new ();
        private static bool isErrorDialogShown;

        public static IServiceProvider? ServiceProvider { get; private set; }

        public static ICurrentUserService CurrentUser =>
            ServiceProvider?.GetService<ICurrentUserService>() ?? AnonymousUser;

        public static Window CreateHomeWindow() =>
            CurrentUser.IsAdmin ? Resolve<AdminHomeWindow>() : Resolve<PublicRecipesWindow>();

        public static Window CreateProfileWindow() =>
            CurrentUser.IsAdmin ? Resolve<AdminProfileWindow>() : Resolve<UserProfileWindow>();

        public static AvatarService Avatars =>
            ServiceProvider?.GetService<AvatarService>() ?? throw new InvalidOperationException("AvatarService не зареєстровано.");

        protected override void OnStartup(StartupEventArgs e)
        {
            this.DispatcherUnhandledException += this.App_DispatcherUnhandledException;
            AppDomain.CurrentDomain.UnhandledException += this.CurrentDomain_UnhandledException;
            TaskScheduler.UnobservedTaskException += this.TaskScheduler_UnobservedTaskException;

            if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "appsettings.json")))
            {
                MessageBox.Show(
                    "Файл налаштувань не знайдено. Перевстановіть програму або зверніться до розробників.",
                    "4taste — помилка конфігурації",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
                this.Shutdown(1);
                return;
            }

            var configuration = new ConfigurationBuilder()
                .SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
                .Build();

            Log.Logger = new LoggerConfiguration()
                .ReadFrom.Configuration(configuration)
                .CreateLogger();

            var services = new ServiceCollection();
            ConfigureServices(services, configuration);

            ServiceProvider = services.BuildServiceProvider();

            var provider = ServiceProvider;
            _ = Task.Run(() => WarmUpDatabaseAsync(provider))
                .ContinueWith(
                    t => Log.Error(t.Exception, "Не вдалося виконати прогрів бази даних"),
                    TaskContinuationOptions.OnlyOnFaulted);

            base.OnStartup(e);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            if (ServiceProvider is IDisposable disposable)
            {
                disposable.Dispose();
            }

            Log.CloseAndFlush();
            base.OnExit(e);
        }

        private static T Resolve<T>()
            where T : Window =>
            ServiceProvider?.GetService<T>() ?? throw new InvalidOperationException($"{typeof(T).Name} не зареєстровано.");

        private static async Task WarmUpDatabaseAsync(IServiceProvider provider)
        {
            var factory = provider.GetRequiredService<IDbContextFactory<AppDbContext>>();
            using (var ctx = await factory.CreateDbContextAsync())
            {
                ctx.EnsureDatabaseReady();
            }

            await BackfillRecipeThumbnailsAsync(provider);

            var subRepo = provider.GetRequiredService<ISubstituteRepository>();
            await subRepo.GetAllergenCatalogAsync();
            await subRepo.GetAllSubstitutesAsync();
        }

        private static async Task BackfillRecipeThumbnailsAsync(IServiceProvider provider)
        {
            var factory = provider.GetRequiredService<IDbContextFactory<AppDbContext>>();
            var generator = provider.GetRequiredService<IImageThumbnailGenerator>();

            using var listContext = await factory.CreateDbContextAsync();
            var ids = await listContext.Recipes
                .AsNoTracking()
                .Where(r => r.Photo != null && r.PhotoThumbnail == null)
                .Select(r => r.Id)
                .ToListAsync();

            foreach (int id in ids)
            {
                using var context = await factory.CreateDbContextAsync();
                var recipe = await context.Recipes.FirstOrDefaultAsync(r => r.Id == id);
                if (recipe?.Photo is null)
                {
                    continue;
                }

                var thumbnail = generator.CreateThumbnail(recipe.Photo);
                if (thumbnail is null)
                {
                    Log.Warning("Не вдалося створити мініатюру для рецепта {RecipeId}", id);
                    continue;
                }

                recipe.PhotoThumbnail = thumbnail;
                await context.SaveChangesAsync();
            }

            if (ids.Count > 0)
            {
                Log.Information("Створено мініатюри для {Count} рецептів", ids.Count);
            }
        }

        private static void ConfigureServices(IServiceCollection services, IConfiguration configuration)
        {
            services.AddLogging();

            services.AddSingleton<ILogger>(_ => Log.Logger);
            string connectionString = configuration.GetConnectionString("DefaultConnection")
                ?? throw new InvalidOperationException("У appsettings.json не знайдено рядок підключення DefaultConnection.");

            services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString), ServiceLifetime.Transient);
            services.AddDbContextFactory<AppDbContext>(options => options.UseNpgsql(connectionString));

            services.AddSingleton<CurrentUserService>();
            services.AddSingleton<ICurrentUserService>(sp => sp.GetRequiredService<CurrentUserService>());
            services.AddSingleton<ICurrentUserSession>(sp => sp.GetRequiredService<CurrentUserService>());
            services.AddSingleton<AvatarService>();

            services.AddScoped<IRepository<Allergy>, AllergyRepository>();
            services.AddScoped<IAllergyService, AllergyService>();
            services.AddScoped<IUserRepository, UserRepository>();
            services.AddScoped<UserService>();
            services.AddScoped<AuthService>();
            services.AddScoped<IAuthService, AuthService>();
            services.AddScoped<MealPlanRepository>();
            services.AddScoped<IMealPlanRepository, MealPlanRepository>();
            services.AddScoped<MealPlanService>();

            services.AddScoped<IRecipeRepository, RecipeRepository>();
            services.AddScoped<IRecipeService, RecipeService>();
            services.AddScoped<ISubstituteRepository, SubstituteRepository>();
            services.AddScoped<ISubstituteService, SubstituteService>();
            services.AddScoped<IRoomMealPlanRepository, RoomMealPlanRepository>();
            services.AddScoped<IRoomMealPlanService, RoomMealPlanService>();
            services.AddScoped<IShoppingListRepository, ShoppingListRepository>();
            services.AddScoped<ShoppingListService>();

            services.AddScoped<IUserWarningRepository, UserWarningRepository>();
            services.AddScoped<IUserModerationService, UserModerationService>();

            services.AddSingleton<IRecipeScalingService, RecipeScalingService>();

            services.AddTransient<ManageAllergiesWindow>();
            services.AddTransient<RegisterWindow>();
            services.AddTransient<LoginWindow>();
            services.AddTransient<UserProfileWindow>();
            services.AddTransient<EditProfileWindow>();
            services.AddTransient<CookingHistoryWindow>();
            services.AddTransient<CreateRecipeWindow>();
            services.AddTransient<PublicRecipesWindow>();
            services.AddTransient<MyRecipesWindow>();
            services.AddTransient<EditRecipeWindow>();
            services.AddTransient<EditIngredientsWindow>();
            services.AddTransient<IFridgeRepository, FridgeRepository>();
            services.AddTransient<IFridgeService, FridgeService>();
            services.AddTransient<IFavoriteRepository, FavoriteRepository>();
            services.AddScoped<IReviewRepository, ReviewRepository>();
            services.AddScoped<IReviewService, ReviewService>();
            services.AddScoped<IRoomRepository, RoomRepository>();
            services.AddScoped<IRoomService, RoomService>();
            services.AddScoped<IAdminService, AdminService>();
            services.AddTransient<AdminHomeWindow>();
            services.AddTransient<AdminProfileWindow>();
            services.AddTransient<CreateRoomWindow>();
            services.AddTransient<RoomDetailsWindow>();
            services.AddSingleton<IImageThumbnailGenerator, WpfImageThumbnailGenerator>();
            services.AddScoped<IRecipeCategoryRepository, RecipeCategoryRepository>();
            services.AddScoped<IRecipeCategoryService, RecipeCategoryService>();
            services.AddTransient<AdminCategoriesWindow>();

            services.AddScoped<IRecipeShareRepository, RecipeShareRepository>();
            services.AddScoped<IRecipeShareService, RecipeShareService>();

            services.AddSingleton<IClipboardService, WpfClipboardService>();
        }

        private static void ShowErrorOnce(string message)
        {
            lock (ErrorDialogLock)
            {
                if (isErrorDialogShown)
                {
                    return;
                }

                isErrorDialogShown = true;
            }

            try
            {
                MessageBox.Show(message, "Помилка", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                lock (ErrorDialogLock)
                {
                    isErrorDialogShown = false;
                }
            }
        }

        private void App_DispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            Log.Error(e.Exception, "Непередбачувана критична помилка в UI потоці (DispatcherUnhandledException)");
            e.Handled = true;

            ShowErrorOnce(
                ConnectionErrorDetector.IsConnectionProblem(e.Exception)
                    ? "Не вдалося звернутися до бази даних. Перевірте підключення до інтернету та спробуйте ще раз."
                    : "Виникла технічна помилка. Спробуйте пізніше.\n\nЯкщо помилка повторюється, перезапустіть програму.");
        }

        private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            if (e.ExceptionObject is Exception ex)
            {
                Log.Fatal(ex, "Критична неперехоплена помилка домену застосунку (AppDomain.UnhandledException)");
            }
        }

        private void TaskScheduler_UnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            Log.Error(e.Exception, "Неперехоплена помилка фонової задачі (TaskScheduler.UnobservedTaskException)");
            e.SetObserved();
        }
    }
}

