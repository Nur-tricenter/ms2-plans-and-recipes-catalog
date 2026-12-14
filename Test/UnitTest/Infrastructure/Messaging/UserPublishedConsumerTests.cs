using Catalog.Infrastructure.Messaging.Consumers;
using Catalog.Infrastructure.Persistence.StoredModel.Entities;
using Catalog.Tests.Infrastructure.Projection;
using Microsoft.Extensions.Logging;
using Moq;
using Nur.Tricenter.Integration.Messages.Identity;
using Xunit;

namespace Catalog.Tests.Infrastructure.Messaging
{
    public class UserPublishedConsumerTests
    {
        private readonly Mock<ILogger<UserPublishedConsumer>> _loggerMock = new();

        private static UserPublished NewMessage(Guid userId, string userName, string email, bool administrator) =>
            new("correlation-id", "identity")
            {
                UserId = userId,
                UserName = userName,
                Email = email,
                IsAdministrator = administrator,
                Scopes = Array.Empty<string>()
            };

        [Fact]
        public async Task HandleAsync_NewUser_StagesTheAuthorProjection()
        {
            // Arrange
            using var context = StoredDbContextFactory.Create();
            var consumer = new UserPublishedConsumer(context, _loggerMock.Object);
            var userId = Guid.NewGuid();

            // Act
            await consumer.HandleAsync(NewMessage(userId, "Ana", "ana@example.com", true));

            // Assert
            var entry = Assert.Single(context.ChangeTracker.Entries<PlanAuthorModel>());
            Assert.Equal(Microsoft.EntityFrameworkCore.EntityState.Added, entry.State);
            Assert.Equal(userId, entry.Entity.UserId);
            Assert.Equal("Ana", entry.Entity.UserName);
            Assert.Equal("ana@example.com", entry.Entity.Email);
            Assert.True(entry.Entity.IsAdministrator);
        }

        [Fact]
        public async Task HandleAsync_RedeliveredUser_RefreshesTheExistingRow()
        {
            // Arrange
            using var context = StoredDbContextFactory.Create();
            var userId = Guid.NewGuid();
            context.PlanAuthors.Add(new PlanAuthorModel(userId, "Old Name", "old@example.com", false));
            await context.SaveChangesAsync();
            context.ChangeTracker.Clear();
            var consumer = new UserPublishedConsumer(context, _loggerMock.Object);

            // Act
            await consumer.HandleAsync(NewMessage(userId, "Ana", "ana@example.com", true));

            // Assert
            var entry = Assert.Single(context.ChangeTracker.Entries<PlanAuthorModel>());
            Assert.Equal(Microsoft.EntityFrameworkCore.EntityState.Modified, entry.State);
            Assert.Equal("Ana", entry.Entity.UserName);
            Assert.Equal("ana@example.com", entry.Entity.Email);
            Assert.True(entry.Entity.IsAdministrator);
        }
    }
}
