using System.Security.Claims;
using Dapper;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using MySqlConnector;

namespace NerdyLogistics.Web;

public static class CurrentCustomer
{
    /// <summary>The random ID of the customer who is logged in.</summary>
    public static string CustomerId(this ClaimsPrincipal user) => user.FindFirstValue(ClaimTypes.NameIdentifier)!;
}

public sealed record Customer(string CustomerId, string Name)
{
    /// <summary>What the login cookie holds: the random ID and the name, never the email.</summary>
    public ClaimsPrincipal ToPrincipal() => new(new ClaimsIdentity(
        [new(ClaimTypes.NameIdentifier, CustomerId), new(ClaimTypes.Name, Name)],
        CookieAuthenticationDefaults.AuthenticationScheme));
}

/// <summary>Everything stored about a customer, except the password hash.</summary>
public sealed record CustomerData(string CustomerId, string Name, string Email, DateTime CreatedAt);

/// <summary>Customer accounts, in the customer database that only this page can reach (D-32).</summary>
public sealed class Customers(MySqlDataSource database, IPasswordHasher<Customer> hasher)
{
    private sealed record Login(string CustomerId, string Name, string PasswordHash);

    // Checked when the email is unknown, so that the answer takes as long as for a wrong password.
    private readonly string _unknownCustomerHash = hasher.HashPassword(null!, Guid.NewGuid().ToString());

    /// <summary>Null when the email already has an account.</summary>
    public async Task<Customer?> CreateAsync(string name, string email, string password, CancellationToken ct)
    {
        var customer = new Customer($"cus-{Guid.CreateVersion7():N}", name.Trim());
        await using var connection = await database.OpenConnectionAsync(ct);
        try
        {
            await connection.ExecuteAsync(new CommandDefinition(
                "INSERT INTO customers (customer_id, email, name, password_hash) VALUES (@CustomerId, @Email, @Name, @Hash)",
                new { customer.CustomerId, Email = Normalize(email), customer.Name, Hash = hasher.HashPassword(customer, password) },
                cancellationToken: ct));
            return customer;
        }
        catch (MySqlException e) when (e.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
        {
            return null;
        }
    }

    /// <summary>Null when the email or the password is wrong, without saying which.</summary>
    public async Task<Customer?> LogInAsync(string email, string password, CancellationToken ct)
    {
        await using var connection = await database.OpenConnectionAsync(ct);
        var login = await connection.QuerySingleOrDefaultAsync<Login>(new CommandDefinition(
            "SELECT customer_id AS CustomerId, name AS Name, password_hash AS PasswordHash FROM customers WHERE email = @Email",
            new { Email = Normalize(email) }, cancellationToken: ct));
        var result = hasher.VerifyHashedPassword(null!, login?.PasswordHash ?? _unknownCustomerHash, password);
        return login is null || result == PasswordVerificationResult.Failed ? null : new Customer(login.CustomerId, login.Name);
    }

    /// <summary>Null when the account is deleted.</summary>
    public async Task<CustomerData?> FindAsync(string customerId, CancellationToken ct)
    {
        await using var connection = await database.OpenConnectionAsync(ct);
        return await connection.QuerySingleOrDefaultAsync<CustomerData>(new CommandDefinition(
            "SELECT customer_id AS CustomerId, name AS Name, email AS Email, created_at AS CreatedAt FROM customers WHERE customer_id = @customerId",
            new { customerId }, cancellationToken: ct));
    }

    /// <summary>
    /// Deletes everything that tells who the customer is. The other services keep the random ID, which then points to nobody.
    /// False when the password is wrong.
    /// </summary>
    public async Task<bool> DeleteAsync(string customerId, string password, CancellationToken ct)
    {
        await using var connection = await database.OpenConnectionAsync(ct);
        var hash = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            "SELECT password_hash FROM customers WHERE customer_id = @customerId", new { customerId }, cancellationToken: ct));
        if (hash is null || hasher.VerifyHashedPassword(null!, hash, password) == PasswordVerificationResult.Failed) return false;
        await connection.ExecuteAsync(new CommandDefinition(
            "DELETE FROM customers WHERE customer_id = @customerId", new { customerId }, cancellationToken: ct));
        return true;
    }

    private static string Normalize(string email) => email.Trim().ToLowerInvariant();
}
