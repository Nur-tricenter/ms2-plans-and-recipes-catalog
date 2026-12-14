using Catalog.Domain.Primitives;
using Xunit;

namespace Catalog.Tests.Domain
{
    public class BussinessRuleValidationExceptionTests
    {
        private sealed class BrokenRuleStub : IBussinessRule
        {
            public string Message => "the rule message";

            public bool IsValid() => false;
        }

        [Fact]
        public void Constructor_WithABrokenRule_ExposesItAndItsMessage()
        {
            // Arrange
            var rule = new BrokenRuleStub();

            // Act
            var exception = new BussinessRuleValidationException(rule);

            // Assert
            Assert.Same(rule, exception.BrokenRule);
            Assert.Equal("the rule message", exception.Details);
        }

        [Fact]
        public void Constructor_WithAMessage_UsesItAsDetails()
        {
            // Arrange
            const string message = "Portion must be greater than zero";

            // Act
            var exception = new BussinessRuleValidationException(message);

            // Assert
            Assert.Null(exception.BrokenRule);
            Assert.Equal(message, exception.Details);
            Assert.Equal(message, exception.Message);
        }

        [Fact]
        public void ToString_WithABrokenRule_PrefixesItsFullName()
        {
            // Arrange
            var exception = new BussinessRuleValidationException(new BrokenRuleStub());

            // Act
            var text = exception.ToString();

            // Assert
            Assert.Equal($"{typeof(BrokenRuleStub).FullName}: the rule message", text);
        }

        [Fact]
        public void ToString_WithoutABrokenRule_UsesTheGenericName()
        {
            // Arrange
            var exception = new BussinessRuleValidationException("plain failure");

            // Act
            var text = exception.ToString();

            // Assert
            Assert.Equal("BussinessRule: plain failure", text);
        }
    }
}
