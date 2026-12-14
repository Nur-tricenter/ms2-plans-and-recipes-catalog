// lint-staged: runs the linter only on the files that are in the commit.
// It is triggered by .husky/pre-commit. If the format does not comply with
// the .editorconfig (4 spaces in .cs), dotnet format exits with a code != 0
// and the commit is cancelled.
const path = require('node:path');

// lint-staged hands over absolute paths; dotnet format --include expects
// paths relative to the repository root.
const relative = (files) =>
    files.map((file) => `"${path.relative(process.cwd(), file)}"`).join(' ');

module.exports = {
    '*.cs': (files) =>
        `dotnet format whitespace ms2-plans-and-recipes-catalog.slnx --verify-no-changes --include ${relative(files)}`,
};
