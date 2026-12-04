namespace PTS.Web.ViewModels;

// One factory tab (id, label, number of records) used by the shared _FactoryTabNav partial.
public record FactoryTabItem(string Id, string Name, int Count);
