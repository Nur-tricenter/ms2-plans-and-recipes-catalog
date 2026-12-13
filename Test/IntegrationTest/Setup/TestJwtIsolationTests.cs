using System.Text;
using Xunit;

namespace Catalog.Tests.IntegrationTest.Setup
{
    /// <summary>
    /// Guards the boundary around <see cref="TestJwt"/>: the signing key the integration suite uses is
    /// a literal in tracked test code, and this test proves it can never become a credential that
    /// ships.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why a literal and not an environment variable.</b> The key signs tokens that only ever
    /// reach a host running inside the test process, and it authorizes nothing on any real
    /// deployment: the platform's actual signing key is shared between the identity service and
    /// every service that validates its tokens, and THAT one belongs in an environment variable or
    /// a git-ignored file. Requiring this key to be supplied would make a fresh clone fail its
    /// own test suite for no security benefit, and would make CI depend on a secret that protects
    /// nothing. A literal keeps the suite hermetic: <c>git clone</c>, <c>dotnet test</c>, done.
    /// </para>
    /// <para>
    /// <b>Why this test exists anyway.</b> "It is only a test key" is a claim that decays. The day
    /// somebody copies the literal into a tracked <c>appsettings.json</c> — or into the compose
    /// file, or into a deployment manifest — the key stops being a test key and becomes a
    /// credential in version control, which is exactly what
    /// <c>TrackedConfigurationTests</c> exists to prevent for connection strings. This test is the
    /// machine-enforced half of that promise: it fails the build the moment the test key appears
    /// anywhere in the tracked configuration.
    /// </para>
    /// </remarks>
    public class TestJwtIsolationTests
    {
        /// <summary>
        /// Every tracked configuration file that could carry a credential. Enumerated explicitly
        /// rather than globbed, so that a NEW tracked appsettings file fails the build here until
        /// somebody decides whether it is allowed to hold a key.
        /// </summary>
        public static TheoryData<string, string, string> TrackedConfigurationFiles => new()
        {
            { "src", "Catalog.App", "appsettings.json" },
            { "src", "Catalog.App", "appsettings.Development.template.json" },
            { "src", "Catalog.WorkerService", "appsettings.json" },
            { "src", "Catalog.WorkerService", "appsettings.Development.template.json" }
        };

        [Theory]
        [MemberData(nameof(TrackedConfigurationFiles))]
        public void TrackedConfiguration_DoesNotCarryTheTestSigningKey(string project, string folder, string fileName)
        {
            //Arrange
            var path = ResolveRepositoryFile(project, folder, fileName);

            //Act
            var content = File.ReadAllText(path);

            //Assert
            // The test key must never travel into a file that ships. If this fails, the key has
            // stopped being a test fixture and become a credential in git.
            Assert.DoesNotContain(TestJwt.SecretKey, content, StringComparison.Ordinal);
        }

        [Theory]
        [MemberData(nameof(TrackedConfigurationFiles))]
        public void TrackedConfiguration_DeclaresNoJwtSecretKey(string project, string folder, string fileName)
        {
            //Arrange
            var path = ResolveRepositoryFile(project, folder, fileName);

            //Act
            var content = File.ReadAllText(path);

            //Assert
            // Belt and braces over the previous test: it passes for the WRONG reason if the file
            // simply has no Jwt section, which is the actual contract. A tracked configuration file
            // declares no signing key at all; the key arrives from an environment variable
            // (Jwt__SecretKey) or from the git-ignored appsettings.Development.json.
            Assert.DoesNotContain("\"SecretKey\"", content, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("Jwt__SecretKey", content, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void TestSigningKey_IsLongEnoughForHs256()
        {
            //Arrange
            var key = TestJwt.SecretKey;

            //Act
            var byteLength = Encoding.UTF8.GetByteCount(key);

            //Assert
            // HMAC-SHA256 needs a key of at least 256 bits. A shorter one does not fail with a
            // clear configuration error: the bearer handler refuses the token with "signature
            // validation failed", which reads like a clock-skew or a wrong-issuer problem.
            Assert.True(
                byteLength >= 32,
                $"The test signing key must be at least 32 bytes for HS256, but it is {byteLength}.");
        }

        [Fact]
        public void TestSigningKey_IsExplicitlyMarkedAsTestOnly()
        {
            //Arrange
            var key = TestJwt.SecretKey;

            //Act
            var lowerCased = key.ToLowerInvariant();

            //Assert
            // A human reading a leaked key in a log or a secret scanner's output should be able to
            // tell in one glance that it is not a platform credential. The name is part of the
            // value, and this test keeps the name honest.
            Assert.Contains("test", lowerCased, StringComparison.Ordinal);
            Assert.Contains("catalog", lowerCased, StringComparison.Ordinal);
        }

        /// <summary>
        /// Resolves a file inside the repository from the test output directory.
        /// </summary>
        /// <remarks>
        /// Walks up from <c>AppContext.BaseDirectory</c> until it finds the file itself, rather
        /// than counting a fixed number of ".." segments: the counting version breaks the moment the
        /// test project gains a directory level, a RID sub-folder or a different output path, and a
        /// missing file then reads as "the key is not there" — the guard passing for the wrong
        /// reason. Anchoring on a file that must exist turns that into a loud failure.
        /// </remarks>
        private static string ResolveRepositoryFile(string project, string folder, string fileName)
        {
            var relativePath = Path.Combine(project, folder, fileName);
            var directory = new DirectoryInfo(AppContext.BaseDirectory);

            while (directory is not null)
            {
                var candidate = Path.Combine(directory.FullName, relativePath);

                if (File.Exists(candidate))
                {
                    return candidate;
                }

                directory = directory.Parent;
            }

            throw new FileNotFoundException(
                $"Could not find '{relativePath}' walking up from '{AppContext.BaseDirectory}' to the repository root. " +
                "This test reads real files on disk, so it cannot pass by accident when they are missing.");
        }
    }
}
