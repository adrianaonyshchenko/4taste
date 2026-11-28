using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using FourTaste.ApplicationCore.Entities;
using FourTaste.ApplicationCore.Interfaces;
using FourTaste.ApplicationCore.Results;
using Serilog;

namespace FourTaste.ApplicationCore.Services
{
    public class ShoppingListService
    {
        private readonly IShoppingListRepository _shoppingListRepository;
        private readonly IRoomMealPlanRepository _mealPlanRepository;
        private readonly ILogger _logger;

        public ShoppingListService(
            IShoppingListRepository shoppingListRepository,
            IRoomMealPlanRepository mealPlanRepository,
            ILogger logger)
        {
            _shoppingListRepository = shoppingListRepository;
            _mealPlanRepository = mealPlanRepository;
            _logger = logger;
        }

        public async Task<Result<List<ShoppingListItem>>> GetByRoomIdAsync(int roomId)
        {
            if (roomId <= 0)
            {
                _logger.Warning("Некоректний RoomId ({RoomId}) при отриманні списку покупок.", roomId);
                return Result<List<ShoppingListItem>>.Failure("Некоректний ідентифікатор кімнати.");
            }

            var items = await _shoppingListRepository.GetByRoomIdAsync(roomId);
            return Result<List<ShoppingListItem>>.Success(items);
        }

        public async Task<Result<ShoppingListItem>> AddManualItemAsync(int roomId, string productName, decimal quantity, string unit)
        {
            if (roomId <= 0)
            {
                _logger.Warning("Некоректний RoomId ({RoomId}) при ручному додаванні продукту.", roomId);
                return Result<ShoppingListItem>.Failure("Некоректний ідентифікатор кімнати.");
            }

            string trimmedName = productName?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(trimmedName))
            {
                _logger.Warning("Спроба додати продукт з порожньою назвою у кімнаті {RoomId}.", roomId);
                return Result<ShoppingListItem>.Failure("Введіть назву продукту.");
            }

            decimal validQuantity = quantity > 0 ? quantity : 1m;
            string validUnit = string.IsNullOrWhiteSpace(unit) ? "шт" : unit.Trim();
            string formattedName = char.ToUpper(trimmedName[0]) + (trimmedName.Length > 1 ? trimmedName.Substring(1) : string.Empty);

            var newItem = new ShoppingListItem
            {
                RoomId = roomId,
                ProductName = formattedName,
                Quantity = validQuantity,
                Unit = validUnit,
                IsChecked = false
            };

            await _shoppingListRepository.AddAsync(newItem);
            _logger.Information("Вручну додано продукт «{ProductName}» ({Quantity} {Unit}) до списку кімнати {RoomId}.", newItem.ProductName, newItem.Quantity, newItem.Unit, roomId);

            return Result<ShoppingListItem>.Success(newItem);
        }

        public async Task<Result> RemoveItemAsync(int roomId, int itemId)
        {
            if (roomId <= 0 || itemId <= 0)
            {
                _logger.Warning("Некоректні параметри RoomId ({RoomId}) або ItemId ({ItemId}) при видаленні продукту.", roomId, itemId);
                return Result.Failure("Некоректний ідентифікатор продукту або кімнати.");
            }

            await _shoppingListRepository.DeleteAsync(roomId, itemId);
            _logger.Information("Видалено продукт з Id {ItemId} зі списку покупок кімнати {RoomId}.", itemId, roomId);

            return Result.Success();
        }

        public async Task<Result<ShoppingListItem>> ToggleMarkAsync(int roomId, int itemId, int userId, string userName)
        {
            if (roomId <= 0 || itemId <= 0)
            {
                _logger.Warning("Некоректні параметри RoomId ({RoomId}) або ItemId ({ItemId}) при позначенні продукту.", roomId, itemId);
                return Result<ShoppingListItem>.Failure("Некоректний ідентифікатор продукту або кімнати.");
            }

            if (userId <= 0)
            {
                _logger.Warning("Спроба позначити продукт {ItemId} неавторизованим користувачем.", itemId);
                return Result<ShoppingListItem>.Failure("Увійдіть у систему, щоб позначати продукти.");
            }

            var item = await _shoppingListRepository.GetByIdAsync(roomId, itemId);
            if (item == null)
            {
                _logger.Warning("Продукт {ItemId} не знайдено у списку кімнати {RoomId}.", itemId, roomId);
                return Result<ShoppingListItem>.Failure("Продукт не знайдено. Можливо, його вже видалили.");
            }

            if (item.IsChecked && item.CheckedByUserId.HasValue && item.CheckedByUserId.Value != userId)
            {
                _logger.Information("Користувач {UserId} намагався змінити позначку продукту {ItemId}, яку поставив інший учасник.", userId, itemId);
                return Result<ShoppingListItem>.Failure($"Цей продукт уже купує {item.CheckedByName ?? "інший учасник"}.");
            }

            if (item.IsChecked)
            {
                item.IsChecked = false;
                item.CheckedByUserId = null;
                item.CheckedByName = null;
            }
            else
            {
                item.IsChecked = true;
                item.CheckedByUserId = userId;
                item.CheckedByName = string.IsNullOrWhiteSpace(userName) ? "Учасник" : userName.Trim();
            }

            await _shoppingListRepository.UpdateMarkAsync(item);
            _logger.Information("Користувач {UserId} змінив позначку продукту {ItemId} у кімнаті {RoomId} на {IsChecked}.", userId, itemId, roomId, item.IsChecked);

            return Result<ShoppingListItem>.Success(item);
        }

        public async Task<Result> ClearListAsync(int roomId)
        {
            if (roomId <= 0)
            {
                _logger.Warning("Некоректний RoomId ({RoomId}) при очищенні списку покупок.", roomId);
                return Result.Failure("Некоректний ідентифікатор кімнати.");
            }

            await _shoppingListRepository.ClearRoomListAsync(roomId);
            _logger.Information("Очищено список покупок для кімнати {RoomId}.", roomId);

            return Result.Success();
        }

        public async Task<Result<string?>> GenerateShoppingListFromMealPlanAsync(int roomId)
        {
            if (roomId <= 0)
            {
                _logger.Warning("Помилка валідації: некоректний RoomId ({RoomId}) при генерації списку покупок.", roomId);
                return Result<string?>.Failure("Некоректний ідентифікатор кімнати.");
            }

            _logger.Information("Початок генерації списку покупок для кімнати {RoomId}.", roomId);

            await _shoppingListRepository.ClearRoomListAsync(roomId);

            var mealPlans = await _mealPlanRepository.GetByRoomIdWithRecipesAsync(roomId);

            if (mealPlans == null || mealPlans.Count == 0)
            {
                return Result<string?>.Success("Спільне меню порожнє. Немає страв для генерації списку.");
            }

            var manualPlans = mealPlans.Where(m => !m.RecipeId.HasValue || m.Recipe == null).ToList();
            string? warningMessage = null;
            if (manualPlans.Count > 0)
            {
                var manualNames = string.Join(", ", manualPlans.Select(m => $"«{m.RecipeName}»"));
                warningMessage = $"У вашому меню є страви, додані вручну ({manualNames}). Їхні інгредієнти не додано до списку автоматично — ви можете додати потрібні продукти вручну нижче.";
            }

            var aggregatedIngredients = new Dictionary<(string Name, string Unit), decimal>();

            foreach (var plan in mealPlans)
            {
                if (plan.Recipe?.Ingredients != null)
                {
                    foreach (var ingredient in plan.Recipe.Ingredients)
                    {
                        if (string.IsNullOrWhiteSpace(ingredient.Name))
                        {
                            continue;
                        }

                        string productName = ingredient.Name.Trim();
                        decimal parsedQuantity = 1;
                        string unitName = string.Empty;

                        if (!string.IsNullOrWhiteSpace(ingredient.Amount))
                        {
                            var amountStr = ingredient.Amount.Trim();
                            var match = Regex.Match(amountStr, @"^([\d\.,]+)");
                            if (match.Success)
                            {
                                var numPart = match.Groups[1].Value.Replace(',', '.');
                                if (decimal.TryParse(numPart, NumberStyles.Any, CultureInfo.InvariantCulture, out decimal q))
                                {
                                    parsedQuantity = q;
                                }

                                unitName = amountStr.Substring(match.Length).Trim();
                            }
                            else
                            {
                                unitName = amountStr;
                            }
                        }

                        string normalizedName = productName.ToLowerInvariant();
                        string normalizedUnit = unitName.ToLowerInvariant();
                        var key = (Name: normalizedName, Unit: normalizedUnit);

                        if (aggregatedIngredients.ContainsKey(key))
                        {
                            aggregatedIngredients[key] += parsedQuantity;
                        }
                        else
                        {
                            aggregatedIngredients[key] = parsedQuantity;
                        }
                    }
                }
            }

            var newItems = new List<ShoppingListItem>();
            foreach (var kvp in aggregatedIngredients)
            {
                string formattedName = char.ToUpper(kvp.Key.Name[0]) + (kvp.Key.Name.Length > 1 ? kvp.Key.Name.Substring(1) : string.Empty);
                newItems.Add(new ShoppingListItem
                {
                    RoomId = roomId,
                    ProductName = formattedName,
                    Quantity = kvp.Value,
                    Unit = kvp.Key.Unit,
                    IsChecked = false
                });
            }

            if (newItems.Count > 0)
            {
                await _shoppingListRepository.AddRangeAsync(newItems);
            }

            _logger.Information("Список покупок для кімнати {RoomId} успішно згенеровано. Додано {Count} позицій.", roomId, newItems.Count);
            return Result<string?>.Success(warningMessage);
        }
    }
}
