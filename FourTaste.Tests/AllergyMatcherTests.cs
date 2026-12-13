using System.Collections.Generic;
using FourTaste.ApplicationCore.Entities;
using FourTaste.ApplicationCore.Services;
using Xunit;

namespace FourTaste.Tests
{
    public class AllergyMatcherTests
    {
        private static List<AllergenCatalogItem> CreateSampleCatalog() => new ()
        {
            new AllergenCatalogItem
            {
                Code = "MILK",
                NameUk = "Молоко",
                Keywords = "молоко, вершки, сир, сметана, масло вершкове"
            },
            new AllergenCatalogItem
            {
                Code = "NUTS",
                NameUk = "Горіхи",
                Keywords = "арахіс, фундук, мигдаль, волоський горіх"
            }
        };

        [Theory]
        [InlineData(null, "")]
        [InlineData("   ", "")]
        [InlineData("  МоЛоКо ", "молоко")]
        public void Normalize_ShouldTrimAndLowercase(string? input, string expected)
        {
            Assert.Equal(expected, AllergyMatcher.Normalize(input));
        }

        [Fact]
        public void ResolveUserAllergenCodes_ShouldMatchByNameKeywordAndCode()
        {
            var catalog = CreateSampleCatalog();
            var codes = AllergyMatcher.ResolveUserAllergenCodes(new[] { "вершки", "NUTS" }, catalog);

            Assert.Contains("MILK", codes);
            Assert.Contains("NUTS", codes);
            Assert.Equal(2, codes.Count);
        }

        [Fact]
        public void IsIngredientAllergenic_ShouldReturnTrue_WhenMatchesDirectOrViaCatalogKeyword()
        {
            var catalog = CreateSampleCatalog();
            var userAllergens = new[] { "Молоко" };

            Assert.True(AllergyMatcher.IsIngredientAllergenic("Молоко 2.5%", userAllergens, catalog));
            Assert.True(AllergyMatcher.IsIngredientAllergenic("Вершки 33%", userAllergens, catalog));
            Assert.False(AllergyMatcher.IsIngredientAllergenic("Куряче філе", userAllergens, catalog));
        }

        [Fact]
        public void IsIngredientAllergenic_ShouldReturnFalse_WhenInputsEmpty()
        {
            var catalog = CreateSampleCatalog();

            Assert.False(AllergyMatcher.IsIngredientAllergenic("", new[] { "Молоко" }, catalog));
            Assert.False(AllergyMatcher.IsIngredientAllergenic("Молоко", new string[0], catalog));
        }

        [Fact]
        public void IsSubstituteSafe_ShouldReturnFalse_WhenUnverifiedOrContainsUserAllergen()
        {
            var catalog = CreateSampleCatalog();
            var userCodes = new HashSet<string> { "MILK" };
            var userAllergens = new[] { "Молоко" };

            var unverified = new IngredientSubstitute
            {
                OriginalIngredientName = "Молоко",
                SubstituteName = "Вівсяне молоко",
                AllergenCodes = string.Empty,
                IsVerified = false
            };

            var unsafeByCode = new IngredientSubstitute
            {
                OriginalIngredientName = "Яблуко",
                SubstituteName = "Вершки",
                AllergenCodes = "MILK",
                IsVerified = true
            };

            var safe = new IngredientSubstitute
            {
                OriginalIngredientName = "Молоко",
                SubstituteName = "Кокосовий напій",
                AllergenCodes = string.Empty,
                IsVerified = true
            };

            Assert.False(AllergyMatcher.IsSubstituteSafe(unverified, userCodes, userAllergens, catalog));
            Assert.False(AllergyMatcher.IsSubstituteSafe(unsafeByCode, userCodes, userAllergens, catalog));
            Assert.True(AllergyMatcher.IsSubstituteSafe(safe, userCodes, userAllergens, catalog));
        }

        [Theory]
        [InlineData("Борошно - 200 г", "", "Борошно", "200 г")]
        [InlineData("Цукор (2 ст. л.)", "1 шт.", "Цукор", "2 ст. л.")]
        [InlineData("Яблуко", "", "Яблуко", "1 шт.")]
        public void ExtractCleanNameAndAmount_ShouldParseEmbeddedUnits(
            string rawName,
            string rawAmount,
            string expectedName,
            string expectedAmount)
        {
            var (cleanName, cleanAmount) = AllergyMatcher.ExtractCleanNameAndAmount(rawName, rawAmount);

            Assert.Equal(expectedName, cleanName);
            Assert.Equal(expectedAmount, cleanAmount);
        }

        [Theory]
        [InlineData("200 г", 1.5, "300 г")]
        [InlineData("100-150 мл", 2.0, "200-300 мл")]
        [InlineData("за смаком", 1.5, "за смаком (×1,5)")]
        [InlineData("200 г", 1.0, "200 г")]
        public void CalculateSubstituteAmount_ShouldScaleNumbersAndRanges(string amount, double ratio, string expected)
        {
            Assert.Equal(expected, AllergyMatcher.CalculateSubstituteAmount(amount, ratio));
        }

        [Fact]
        public void ExtractKeywordsAndParseCodes_ShouldSplitAndDeduplicate()
        {
            var keywords = AllergyMatcher.ExtractKeywords("Молоко, сир; молоко\nвершки");
            var codes = AllergyMatcher.ParseCodes("MILK, nuts; MILK / gluten");

            Assert.Equal(new[] { "молоко", "сир", "вершки" }, keywords);
            Assert.Equal(3, codes.Count);
            Assert.Contains("milk", codes);
            Assert.Contains("nuts", codes);
            Assert.Contains("gluten", codes);
        }
    }
}