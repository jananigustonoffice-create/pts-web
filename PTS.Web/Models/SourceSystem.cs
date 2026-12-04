namespace PTS.Web.Models;

// Traceability only for records migrated from the legacy ERP (INVENTRY) vs native PTS records.
// Not used for any ongoing sync - the web app is the system of record after migration.
public enum SourceSystem
{
    Pts = 0,
    Inventory = 1
}
