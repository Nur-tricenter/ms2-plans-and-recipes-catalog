using Catalog.Domain.Factory.Food;
using Catalog.Domain.Factory.MealPlan;
using Catalog.Domain.Factory.Recipe;
using Catalog.Domain.Model.Foods;
using Catalog.Domain.Model.MealPlans;
using Catalog.Domain.Model.Recipes;
using Catalog.Domain.Repository.Food;
using Catalog.Domain.Repository.MealPlan;
using Catalog.Domain.Repository.Recipe;
using Catalog.Domain.ValueObjects;
using Catalog.Infrastructure.Persistence.DomainModel;
using Catalog.Infrastructure.Seed;
using Joseco.DDD.Core.Abstractions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace Catalog.Tests.Infrastructure.Seed
{
    public class DbInitializerTests
    {
        private static DomainDbContext CreateContext() =>
            new(new DbContextOptionsBuilder<DomainDbContext>()
                .UseInMemoryDatabase($"SeedTests_{Guid.NewGuid()}")
                .Options);

        private static DbInitializer CreateInitializer(DomainDbContext context)
        {
            // The repositories write into the SAME in-memory context the initializer reads
            // from, which is what lets the meal-plan seed find the seeded recipes.
            var foodRepo = new Mock<IFoodRepository>();
            foodRepo.Setup(r => r.AddAsync(It.IsAny<Food>()))
                .Callback<Food>(food => context.Foods.Add(food))
                .Returns(Task.CompletedTask);

            var recipeRepo = new Mock<IRecipeRepository>();
            recipeRepo.Setup(r => r.AddAsync(It.IsAny<Recipe>()))
                .Callback<Recipe>(recipe => context.Recipes.Add(recipe))
                .Returns(Task.CompletedTask);

            var mealPlanRepo = new Mock<IMealPlanRepository>();
            mealPlanRepo.Setup(r => r.AddAsync(It.IsAny<MealPlan>()))
                .Callback<MealPlan>(plan => context.MealPlans.Add(plan))
                .Returns(Task.CompletedTask);

            var unitOfWork = new Mock<IUnitOfWork>();
            unitOfWork.Setup(u => u.CommitAsync(It.IsAny<CancellationToken>()))
                .Returns((CancellationToken token) => context.SaveChangesAsync(token));

            return new DbInitializer(
                context,
                new FoodFactory(),
                new RecipeFactory(),
                new MealPlanFactory(),
                foodRepo.Object,
                recipeRepo.Object,
                mealPlanRepo.Object,
                unitOfWork.Object,
                NullLogger<DbInitializer>.Instance);
        }

        [Fact]
        public async Task Initialize_EmptyDatabase_SeedsFoodsRecipesAndPlans()
        {
            // Arrange
            using var context = CreateContext();
            var initializer = CreateInitializer(context);

            // Act
            await initializer.Initialize();

            // Assert
            Assert.Equal(30, await context.Foods.CountAsync());
            Assert.Equal(25, await context.Recipes.CountAsync());
            Assert.Equal(2, await context.MealPlans.CountAsync());
        }

        [Fact]
        public async Task Initialize_AlreadySeeded_DoesNotSeedAgain()
        {
            // Arrange
            using var context = CreateContext();
            context.Foods.Add(new FoodFactory().Create(
                "MANZANA",
                "FRUTAS",
                UnitOfMeasure.Gram,
                new NutritionalInfo(100, 52, 0.3m, 14, 0.2m)));
            await context.SaveChangesAsync();
            var initializer = CreateInitializer(context);

            // Act
            await initializer.Initialize();

            // Assert
            Assert.Equal(1, await context.Foods.CountAsync());
            Assert.Empty(context.Recipes);
            Assert.Empty(context.MealPlans);
        }
    }
}
