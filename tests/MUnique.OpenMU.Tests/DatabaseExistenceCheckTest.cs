// <copyright file="DatabaseExistenceCheckTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using MUnique.OpenMU.Persistence.EntityFramework;
using Npgsql;

/// <summary>
/// Tests the error detection of the database existence check at the start of the server: only a database server
/// which says that the database doesn't exist leads to a new database, not one which is still starting up.
/// </summary>
[TestFixture]
public class DatabaseExistenceCheckTest
{
    /// <summary>
    /// Tests that the error of the database server is found, also when entity framework wraps it into the exception
    /// of its execution strategy.
    /// </summary>
    /// <param name="sqlState">The error code of the database server.</param>
    [TestCase(PostgresErrorCodes.InvalidCatalogName)]
    [TestCase(PostgresErrorCodes.CannotConnectNow)]
    public void WrappedErrorOfTheDatabaseServerIsFound(string sqlState)
    {
        var error = new PostgresException("message", "FATAL", "FATAL", sqlState);
        var wrapped = new InvalidOperationException("An exception has been raised that is likely due to a transient failure.", error);

        Assert.That(PersistenceContextProvider.FindPostgresException(wrapped)?.SqlState, Is.EqualTo(sqlState));
    }

    /// <summary>
    /// Tests that an exception without an error of the database server, e.g. a refused connection, isn't taken for one.
    /// </summary>
    [Test]
    public void ConnectionErrorIsNoErrorOfTheDatabaseServer()
    {
        var error = new NpgsqlException("Failed to connect to 127.0.0.1:5432", new System.Net.Sockets.SocketException(10061));

        Assert.That(PersistenceContextProvider.FindPostgresException(error), Is.Null);
    }
}
