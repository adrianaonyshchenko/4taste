using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using FourTaste.ApplicationCore.Entities;
using FourTaste.ApplicationCore.Interfaces;
using FourTaste.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace FourTaste.Infrastructure.Repositories
{
    public class ShoppingListRepository : IShoppingListRepository
    {
        private readonly IDbContextFactory<AppDbContext> _contextFactory;

        public ShoppingListRepository(IDbContextFactory<AppDbContext> contextFactory)
        {
            _contextFactory = contextFactory;
        }

        public async Task<List<ShoppingListItem>> GetByRoomIdAsync(int roomId)
        {
            await using var context = await _contextFactory.CreateDbContextAsync();
            return await context.ShoppingListItems
                .AsNoTracking()
                .Where(item => item.RoomId == roomId)
                .ToListAsync();
        }

        public async Task<ShoppingListItem?> GetByIdAsync(int roomId, int itemId)
        {
            await using var context = await _contextFactory.CreateDbContextAsync();
            return await context.ShoppingListItems
                .AsNoTracking()
                .FirstOrDefaultAsync(i => i.RoomId == roomId && i.Id == itemId);
        }

        public async Task UpdateMarkAsync(ShoppingListItem item)
        {
            await using var context = await _contextFactory.CreateDbContextAsync();
            var stored = await context.ShoppingListItems
                .FirstOrDefaultAsync(i => i.RoomId == item.RoomId && i.Id == item.Id);

            if (stored == null)
            {
                return;
            }

            stored.IsChecked = item.IsChecked;
            stored.CheckedByUserId = item.CheckedByUserId;
            stored.CheckedByName = item.CheckedByName;
            await context.SaveChangesAsync();
        }

        public async Task AddRangeAsync(IEnumerable<ShoppingListItem> items)
        {
            await using var context = await _contextFactory.CreateDbContextAsync();
            await context.ShoppingListItems.AddRangeAsync(items);
            await context.SaveChangesAsync();
        }

        public async Task AddAsync(ShoppingListItem item)
        {
            await using var context = await _contextFactory.CreateDbContextAsync();
            await context.ShoppingListItems.AddAsync(item);
            await context.SaveChangesAsync();
        }

        public async Task DeleteAsync(int roomId, int itemId)
        {
            await using var context = await _contextFactory.CreateDbContextAsync();
            var item = await context.ShoppingListItems
                .FirstOrDefaultAsync(i => i.RoomId == roomId && i.Id == itemId);

            if (item != null)
            {
                context.ShoppingListItems.Remove(item);
                await context.SaveChangesAsync();
            }
        }

        public async Task ClearRoomListAsync(int roomId)
        {
            await using var context = await _contextFactory.CreateDbContextAsync();
            var items = await context.ShoppingListItems
                .Where(item => item.RoomId == roomId)
                .ToListAsync();

            if (items.Count > 0)
            {
                context.ShoppingListItems.RemoveRange(items);
                await context.SaveChangesAsync();
            }
        }
    }
}
