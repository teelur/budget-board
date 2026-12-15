using BudgetBoard.WebAPI.Services;
using FluentAssertions;

namespace BudgetBoard.IntegrationTests;

public class DatabaseBackupSchemaTests
{
    [Fact]
    public void IsSchemaOlder_WhenBackupIsMissingAvailableMigrations_ReturnsTrue()
    {
        var result = DatabaseBackupCoordinator.IsSchemaOlder(
            ["migration_1"],
            ["migration_1", "migration_2"]
        );

        result.Should().BeTrue();
    }

    [Fact]
    public void IsSchemaOlder_WhenBackupHasAllAvailableMigrations_ReturnsFalse()
    {
        var result = DatabaseBackupCoordinator.IsSchemaOlder(
            ["migration_1", "migration_2"],
            ["migration_1", "migration_2"]
        );

        result.Should().BeFalse();
    }

    [Fact]
    public void IsSchemaOlder_WhenBackupHasNoMigrationMetadata_ReturnsFalse()
    {
        var result = DatabaseBackupCoordinator.IsSchemaOlder(
            [],
            ["migration_1"]
        );

        result.Should().BeFalse();
    }

    [Fact]
    public void IsSchemaOlder_WhenBackupHasUnknownMigrations_ReturnsFalse()
    {
        var result = DatabaseBackupCoordinator.IsSchemaOlder(
            ["migration_1", "migration_3"],
            ["migration_1", "migration_2"]
        );

        result.Should().BeFalse();
    }
}
