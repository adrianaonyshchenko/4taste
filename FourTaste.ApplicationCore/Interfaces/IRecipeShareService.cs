using FourTaste.ApplicationCore.Entities;
using FourTaste.ApplicationCore.Models;
using FourTaste.ApplicationCore.Results;
using System.Threading.Tasks;

namespace FourTaste.ApplicationCore.Interfaces
{
    public interface IRecipeShareService
    {
        Task<Result<string>> GeneratePrivateRecipeShareLinkAsync(
            int recipeId,
            int ownerUserId,
            string recipientIdentifier);

        Task<Result<RecipeDetails>> ResolveSharedRecipeLinkAsync(
            string linkOrToken,
            int? viewerUserId);
    }
}