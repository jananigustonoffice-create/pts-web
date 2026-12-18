using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PTS.Web.Models;
using PTS.Web.Services;
using PTS.Web.ViewModels;

namespace PTS.Web.Controllers;

[Authorize(Roles = Roles.Admin + "," + Roles.Supervisor + "," + Roles.Viewer)]
public class CustomerController : Controller
{
    private readonly CustomerService _service;

    public CustomerController(CustomerService service)
    {
        _service = service;
    }

    public async Task<IActionResult> Index(string? q)
    {
        ViewData["Query"] = q;
        return View(await _service.SearchAsync(q));
    }

    // The Add / Edit form opens as a popup on the Customers page (see formmodal.js). Those requests carry this
    // header and get just the form back; a normal browser visit still gets the full page.
    private bool IsAjax => Request.Headers["X-Requested-With"] == "XMLHttpRequest";

    private IActionResult FormView(CustomerFormViewModel model) =>
        IsAjax ? PartialView("_Form", model) : View(model);

    private IActionResult InvalidForm(CustomerFormViewModel model)
    {
        if (!IsAjax) return View(model);
        Response.StatusCode = StatusCodes.Status422UnprocessableEntity;
        return PartialView("_Form", model);
    }

    private IActionResult Saved(string message)
    {
        TempData["Success"] = message;
        return IsAjax ? Json(new { ok = true }) : RedirectToAction(nameof(Index));
    }

    public IActionResult Create() => FormView(new CustomerFormViewModel());

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CustomerFormViewModel model)
    {
        if (await _service.NameExistsAsync(model.CustomerName))
            ModelState.AddModelError(nameof(model.CustomerName), "A customer with this name already exists.");

        if (!ModelState.IsValid)
            return InvalidForm(model);

        await _service.CreateAsync(new Customer { CustomerName = model.CustomerName, CustomerType = model.CustomerType });
        
        return Saved("Customer created.");
    }

    public async Task<IActionResult> Edit(int id)
    {
        var customer = await _service.GetAsync(id);
        if (customer is null) return NotFound();

        return FormView(new CustomerFormViewModel
        {
            CustomerId = customer.CustomerId,
            CustomerName = customer.CustomerName,
            CustomerType = customer.CustomerType
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(CustomerFormViewModel model)
    {
        if (await _service.NameExistsAsync(model.CustomerName, model.CustomerId))
            ModelState.AddModelError(nameof(model.CustomerName), "A customer with this name already exists.");

        if (!ModelState.IsValid)
            return InvalidForm(model);

        await _service.UpdateAsync(new Customer
        {
            CustomerId = model.CustomerId,
            CustomerName = model.CustomerName,
            CustomerType = model.CustomerType
        });
        return Saved("Customer updated.");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var deleted = await _service.DeleteAsync(id);
        TempData[deleted ? "Success" : "Error"] = deleted
            ? "Customer deleted."
            : "This customer has styles linked to it and can't be deleted.";
        return RedirectToAction(nameof(Index));
    }
}
