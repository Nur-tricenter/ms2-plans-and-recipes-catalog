using Catalog.Infrastructure.Observability;
using Joseco.Communication.External.Contracts.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Nur.Tricenter.Integration.Messages.Identity;
using Xunit;

namespace Catalog.Tests.Infrastructure.Observability
{
    public class TracingConsumerTests
    {
        private sealed class InnerStub : IIntegrationMessageConsumer<UserPublished>
        {
            public int Calls { get; private set; }

            public Exception? Failure { get; set; }

            public Task HandleAsync(UserPublished message, CancellationToken cancellationToken = default)
            {
                Calls++;
                return Failure is null ? Task.CompletedTask : Task.FromException(Failure);
            }
        }

        private static UserPublished NewMessage() =>
            new("correlation-id", "identity")
            {
                UserId = Guid.NewGuid(),
                UserName = "Ana",
                Email = "ana@example.com",
                IsAdministrator = false,
                Scopes = Array.Empty<string>()
            };

        private static TracingConsumer<UserPublished, InnerStub> Build(InnerStub inner) =>
            new(inner, NullLogger<TracingConsumer<UserPublished, InnerStub>>.Instance);

        [Fact]
        public async Task HandleAsync_ValidMessage_RunsTheInnerConsumerOnce()
        {
            // Arrange
            var inner = new InnerStub();
            var consumer = Build(inner);

            // Act
            await consumer.HandleAsync(NewMessage());

            // Assert
            Assert.Equal(1, inner.Calls);
        }

        [Fact]
        public async Task HandleAsync_InnerConsumerFails_Rethrows()
        {
            // Arrange
            var inner = new InnerStub { Failure = new InvalidOperationException("boom") };
            var consumer = Build(inner);

            // Act + Assert
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(
                () => consumer.HandleAsync(NewMessage()));
            Assert.Equal("boom", exception.Message);
            Assert.Equal(1, inner.Calls);
        }
    }
}
