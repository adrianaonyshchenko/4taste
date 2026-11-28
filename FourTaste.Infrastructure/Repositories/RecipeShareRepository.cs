using System;
using System.Threading.Tasks;
using FourTaste.ApplicationCore.Entities;
using FourTaste.ApplicationCore.Interfaces;
using FourTaste.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace FourTaste.Infrastructure.Repositories
{
    public class RecipeShareRepository : IRecipeShareRepository
    {
        private readonly IDbContextFactory<AppDbContext> _contextFactory;

        public RecipeShareRepository(IDbContextFactory<AppDbContext> contextFactory)
        {
            _contextFactory = contextFactory;
        }

        public async Task AddAsync(RecipeShareGrant grant)
        {
            grant.CreatedAtUtc = grant.CreatedAtUtc.Kind == DateTimeKind.Unspecified
                ? DateTime.SpecifyKind(grant.CreatedAtUtc, DateTimeKind.Utc)
                : grant.CreatedAtUtc.ToUniversalTime();

            using var context = await _contextFactory.CreateDbContextAsync();
            context.RecipeShareGrants.Add(grant);
            await context.SaveChangesAsync();
        }

        public async Task<RecipeShareGrant?> GetByTokenAsync(string token)
        {
            string normalized = token.Trim().ToLowerInvariant();

            using var context = await _contextFactory.CreateDbContextAsync();
            return await context.RecipeShareGrants
                .AsNoTracking()
                .FirstOrDefaultAsync(g => g.Token == normalized);
        }
    }
}