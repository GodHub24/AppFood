using AppFood.Models;
using AppFood.ViewModels;

namespace AppFood.Factories
{
    public interface IRecipeGenerationRequestFactory
    {
        RecipeGenerationRequest Build(int userId, GenerationFormInput input, IReadOnlyCollection<string> vitamins, IReadOnlyCollection<string> fridgeProducts);
    }
}
