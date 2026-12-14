using Catalog.Domain.ValueObjects;
using Xunit;

namespace Catalog.Tests.Domain
{
    public class PlanAuthorIdTests
    {
        [Fact]
        public void Create_WithARealId_KeepsTheValue()
        {
            // Arrange
            var id = Guid.NewGuid();

            // Act
            var author = PlanAuthorId.Create(id);

            // Assert
            Assert.Equal(id, author.Value);
            Assert.Equal(id.ToString(), author.ToString());
        }

        [Fact]
        public void Create_WithTheEmptyGuid_Throws()
        {
            // Act + Assert
            var exception = Assert.Throws<ArgumentException>(() => PlanAuthorId.Create(Guid.Empty));
            Assert.Equal("value", exception.ParamName);
        }

        [Fact]
        public void Equality_TwoReferencesToTheSameId_AreEqual()
        {
            // Arrange
            var id = Guid.NewGuid();

            // Act
            var left = PlanAuthorId.Create(id);
            var right = PlanAuthorId.Create(id);

            // Assert
            Assert.Equal(left, right);
        }
    }
}
