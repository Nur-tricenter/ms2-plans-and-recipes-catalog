using Catalog.Infrastructure;
using Catalog.Infrastructure.Persistence.DomainModel;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace Catalog.Tests.Infrastructure
{
    public class ExtensionsTests
    {
        [Fact]
        public void AddInfrastructure_WithoutConnectionString_FailsWhenTheContextIsResolved()
        {
            // Arrange
            var services = new ServiceCollection();
            services.AddLogging();
            var configuration = new ConfigurationBuilder().Build();
            services.AddInfrastructure(configuration);
            using var provider = services.BuildServiceProvider();

            // Act
            var exception = Assert.Throws<InvalidOperationException>(
                () => provider.GetRequiredService<DomainDbContext>());

            // Assert
            Assert.Contains(Extensions.ConnectionStringName, exception.Message);
        }
    }
}
