using System.Text;
using System.Text.Json;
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
    /// somebody copies the literal into a tracked <c>appsettings.json</c>, the compose file, a
    /// deployment manifest or the README, the key stops being a test key and becomes a credential
    /// in version control — which is exactly what <c>TrackedConfigurationTests</c> exists to
    /// prevent for connection strings. This test is the machine-enforced half of that promise.
    /// </para>
    /// <para>
    /// <b>Why it scans the whole tree rather than a list of files.</b> An enumerated list of
    /// tracked files is a list that only covers the files somebody thought of when it was written.
    /// A NEW configuration file — a compose file for another environment, a Helm chart, a script —
    /// would simply not be checked, and the key would walk into it unnoticed. Walking the tree
    /// catches every file, including the ones that do not exist yet.
    /// </para>
    /// </remarks>
    public class TestJwtIsolationTests
    {
        /// <summary>
        /// The file that legitimately holds the test signing key: the one that defines it. Every
        /// OTHER file in the repository must be free of it.
        /// </summary>
        private const string KeyDefinitionFile = "Test/IntegrationTest/Setup/TestJwt.cs";

        /// <summary>
        /// Directories that are not part of the repository's source: build output, tooling state,
        /// analysis output and the git database itself. A copy of the compiled test assembly would
        /// contain the key as a string literal, and that copy is not a leak — it is a build
        /// artifact that gets deleted.
        /// </summary>
        /// <remarks>
        /// <para>
        /// The list has to be complete, not representative. The scanner writes the sources it
        /// analyses into <c>.sonarqube/</c> BEFORE the tests run, so a directory that is not
        /// excluded here makes this test fail on a machine that never leaked anything: the file
        /// that carries the key is the scanner's own copy of <c>TestJwt.cs</c>.
        /// </para>
        /// </remarks>
        private static readonly string[] ExcludedDirectories =
        {
            ".git", ".sonarqube", ".sonarlint", ".vs", ".idea", ".vscode",
            "bin", "obj", "TestResults", "coverage", "node_modules"
        };

        /// <summary>
        /// The base configuration files that actually ship. The development TEMPLATES are tracked
        /// on purpose and are supposed to carry local credentials — the connection string and the
        /// RabbitMQ password live there — so they are exempt from the "no credential" rule, exactly
        /// as <c>TrackedConfigurationTests</c> states. What must stay clean is the base file that
        /// every clone, every CI checkout and every published image inherits.
        /// </summary>
        public static TheoryData<string, string> ShippedAppsettingsFiles => new()
        {
            { "src", "Catalog.App" },
            { "src", "Catalog.WorkerService" }
        };

        [Fact]
        public void TestSigningKey_AppearsOnlyInTheFileThatDefinesIt()
        {
            //Arrange
            var repositoryRoot = ResolveRepositoryRoot();
            var definitionPath = Path.Combine(repositoryRoot, KeyDefinitionFile);

            //Act
            var offenders = FindFilesContaining(repositoryRoot, TestJwt.SecretKey)
                .Where(path => !PathsEqual(path, definitionPath))
                .ToArray();

            //Assert
            // Every file in the repository is fair game here, not a curated list of them: the
            // point is that a NEW file cannot become a leak without this test noticing. The key
            // itself is checked in ONE place, and that place is the file that defines it. The
            // directories of build output and analysis output are excluded, because a copy of the
            // sources in one of them is not a leak: it is what the tools wrote.
            Assert.True(
                offenders.Length == 0,
                "The test signing key must exist in exactly one file (" + KeyDefinitionFile + "), but it was also found in:" +
                Environment.NewLine + string.Join(Environment.NewLine, offenders.Select(path => "  " + Path.GetRelativePath(repositoryRoot, path))));
        }

        [Theory]
        [MemberData(nameof(ShippedAppsettingsFiles))]
        public void ShippedAppsettings_DeclaresNoJwtSection(string project, string folder)
        {
            //Arrange
            var path = ResolveRepositoryFile(project, folder, "appsettings.json");

            //Act
            using var document = JsonDocument.Parse(File.ReadAllText(path));

            //Assert
            // The shipped base configuration carries no signing key. It arrives from the
            // Jwt__SecretKey environment variable, or from the git-ignored
            // appsettings.Development.json a developer copies from the template.
            //
            // Note what is NOT asserted: the string "Jwt__SecretKey" must still be allowed to
            // appear in tracked files. The compose file carries it — legitimately, with the
            // platform's own DEV key — and the development template is supposed to document which
            // environment variables it expects. Banning the NAME of the variable would forbid the
            // documentation of how to supply the key, which is the opposite of what this guard is
            // for. What matters is the VALUE: the test key, checked above, and the shipped base
            // file, checked here.
            Assert.False(
                document.RootElement.TryGetProperty("Jwt", out _),
                $"{project}/{folder}/appsettings.json is tracked and ships to every clone, every CI checkout and every published image. " +
                "It must not declare a Jwt section: supply the signing key through the Jwt__SecretKey environment variable, " +
                "or through the git-ignored appsettings.Development.json.");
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
        /// Walks the repository and returns every file whose content contains <paramref name="needle"/>.
        /// </summary>
        /// <remarks>
        /// Binary files are skipped by the NUL-byte heuristic rather than by extension: an
        /// extension allow-list would create exactly the blind spot this test exists to avoid, and
        /// a file with an unexpected extension is precisely the file nobody thought of when the
        /// guard was written.
        /// </remarks>
        private static IEnumerable<string> FindFilesContaining(string repositoryRoot, string needle)
        {
            foreach (var path in EnumerateRepositoryFiles(repositoryRoot))
            {
                if (LooksBinary(path))
                {
                    continue;
                }

                string content;
                try
                {
                    content = File.ReadAllText(path);
                }
                catch (IOException)
                {
                    // A file that cannot be read (locked, being written) is not evidence of a leak
                    // and must not fail the build for being unreadable.
                    continue;
                }
                catch (UnauthorizedAccessException)
                {
                    continue;
                }

                if (content.Contains(needle, StringComparison.Ordinal))
                {
                    yield return path;
                }
            }
        }

        private static IEnumerable<string> EnumerateRepositoryFiles(string repositoryRoot)
        {
            var pending = new Stack<string>();
            pending.Push(repositoryRoot);

            while (pending.Count > 0)
            {
                var directory = pending.Pop();

                foreach (var subdirectory in Directory.EnumerateDirectories(directory))
                {
                    var name = Path.GetFileName(subdirectory);

                    if (!ExcludedDirectories.Contains(name, StringComparer.OrdinalIgnoreCase))
                    {
                        pending.Push(subdirectory);
                    }
                }

                foreach (var file in Directory.EnumerateFiles(directory))
                {
                    yield return file;
                }
            }
        }

        private static bool LooksBinary(string path)
        {
            var sample = new byte[4096];
            var read = 0;

            using (var stream = File.OpenRead(path))
            {
                read = stream.Read(sample, 0, sample.Length);
            }

            for (var i = 0; i < read; i++)
            {
                if (sample[i] == 0)
                {
                    return true;
                }
            }

            return false;
        }

        private static bool PathsEqual(string left, string right) =>
            string.Equals(
                Path.GetFullPath(left).TrimEnd(Path.DirectorySeparatorChar),
                Path.GetFullPath(right).TrimEnd(Path.DirectorySeparatorChar),
                StringComparison.OrdinalIgnoreCase);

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
            var path = Path.Combine(ResolveRepositoryRoot(), project, folder, fileName);

            if (!File.Exists(path))
            {
                throw new FileNotFoundException(
                    $"Could not find '{path}'. This test reads real files on disk, so it cannot pass by accident when they are missing.");
            }

            return path;
        }

        /// <summary>
        /// Walks up from the test output directory until it finds the repository root.
        /// </summary>
        /// <remarks>
        /// Anchored on <c>Directory.Packages.props</c> — the central version manifest, which only
        /// exists at the root of the repository. Anchoring on a directory that must exist (rather
        /// than counting ".." segments) is what makes the result correct when the test project
        /// gains a level, a RID sub-folder or a different output path.
        /// </remarks>
        private static string ResolveRepositoryRoot()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);

            while (directory is not null)
            {
                if (File.Exists(Path.Combine(directory.FullName, "Directory.Packages.props")))
                {
                    return directory.FullName;
                }

                directory = directory.Parent;
            }

            throw new DirectoryNotFoundException(
                $"Could not find the repository root walking up from '{AppContext.BaseDirectory}'. " +
                "This test reads real files on disk, so it cannot pass by accident when they are missing.");
        }
    }
}
