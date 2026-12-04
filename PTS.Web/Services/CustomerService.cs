using Microsoft.EntityFrameworkCore;
using PTS.Web.Data;
using PTS.Web.Models;

namespace PTS.Web.Services;

public class CustomerService
{
    private readonly AppDbContext _db;

    public CustomerService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<List<Customer>> SearchAsync(string? term)
    {
        var query = _db.Customers.Include(c => c.Styles).AsQueryable();
        if (!string.IsNullOrWhiteSpace(term))
        {
            query = query.Where(c => c.CustomerName.Contains(term) || c.CustomerType.Contains(term));
        }
        return await query.OrderByDescending(c => c.CustomerId).ToListAsync();
    }

    public Task<Customer?> GetAsync(int id) =>
        _db.Customers.FirstOrDefaultAsync(c => c.CustomerId == id);

    public Task<bool> NameExistsAsync(string name, int? excludeId = null) =>
        _db.Customers.AnyAsync(c => c.CustomerName == name && (excludeId == null || c.CustomerId != excludeId));

    public async Task<Customer> CreateAsync(Customer customer)
    {
        _db.Customers.Add(customer);
        await _db.SaveChangesAsync();
        return customer;
    }

    public async Task UpdateAsync(Customer customer)
    {
        _db.Customers.Update(customer);
        await _db.SaveChangesAsync();
    }

    public async Task<bool> DeleteAsync(int id)
    {
        var customer = await GetAsync(id);
        if (customer is null) return false;

        var inUse = await _db.Styles.AnyAsync(s => s.CustomerId == id);
        if (inUse) return false;

        _db.Customers.Remove(customer);
        await _db.SaveChangesAsync();
        return true;
    }
}
