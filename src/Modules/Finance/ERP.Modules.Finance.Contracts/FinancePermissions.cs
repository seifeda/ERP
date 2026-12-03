namespace ERP.Modules.Finance.Contracts;

public static class FinancePermissions
{
    public const string AccountsRead = "finance.accounts.read";
    public const string AccountsWrite = "finance.accounts.write";
    public const string PeriodsRead = "finance.periods.read";
    public const string PeriodsManage = "finance.periods.manage";
    public const string JournalsRead = "finance.journals.read";
    public const string JournalsWrite = "finance.journals.write";
    public const string JournalsPost = "finance.journals.post";
    public const string InvoicesRead = "finance.invoices.read";
    public const string InvoicesWrite = "finance.invoices.write";
    public const string PaymentsWrite = "finance.payments.write";
    public const string ReportsRead = "finance.reports.read";
}
