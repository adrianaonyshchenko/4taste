using System.Threading.Tasks;
using FourTaste.ApplicationCore.Entities;

namespace FourTaste.ApplicationCore.Interfaces
{
    public interface IRecipeShareRepository
    {
        Task AddAsync(RecipeShareGrant grant);

        Task<RecipeShareGrant?> GetByTokenAsync(string token);
    }
}