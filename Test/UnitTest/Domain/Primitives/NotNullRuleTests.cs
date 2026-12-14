using Catalog.Domain.Primitives;
using Xunit;

namespace Catalog.Tests.Domain
{
    public class NotNullRuleTests
    {
        [Fact]
        public void IsValid_WithAnObject_ReturnsTrue()
        {
            // Arrange
            var rule = new NotNullRule(new object());

            // Act
            var valid = rule.IsValid();

            // Assert
            Assert.True(valid);
        }

        [Fact]
        public void IsValid_WithNull_ReturnsFalse()
        {
            // Arrange
            var rule = new NotNullRule(null!);

            // Act
            var valid = rule.IsValid();

            // Assert
            Assert.False(valid);
        }

        [Fact]
        public void Message_Always_DescribesTheMissingObject()
        {
            // Arrange
            var rule = new NotNullRule(null!);

            // Act
            var message = rule.Message;

            // Assert
            Assert.Equal("Object cannot be null", message);
        }
    }
}
