export interface ITransactionImport {
  date: string | null;
  merchantName: string | null;
  category: string | null;
  amount: number | null;
  account: string | null;
  notes: string | null;
}

export interface ITransactionImportTableData extends ITransactionImport {
  uid: number;
  type: string | null;
}

export interface ITransactionImportDuplicateOptions {
  filterDuplicates: boolean;
  filterByOptions: {
    date: boolean;
    merchantName: boolean;
    category: boolean;
    amount: boolean;
    account: boolean;
  };
}

export interface ITransactionImportDuplicateFieldAvailability {
  date: boolean;
  merchantName: boolean;
  category: boolean;
  amount: boolean;
  account: boolean;
}

export type TransactionImportDuplicateField =
  keyof ITransactionImportDuplicateFieldAvailability;

export interface IAccountNameToIDKeyValuePair {
  accountName: string;
  accountID: string;
}

export interface ITransactionImportRequest {
  transactions: ITransactionImport[];
  accountNameToIDMap: IAccountNameToIDKeyValuePair[];
}

export interface ITransactionImportJobResponse {
  id: string;
  status: string;
  totalCount: number;
  processedCount: number;
  succeededCount: number;
  failedCount: number;
  progressPercentage: number;
  errorMessage: string | null;
  cancellationRequested: boolean;
  createdAt: string;
  startedAt: string | null;
  completedAt: string | null;
}

export interface ITransactionCreateRequest {
  syncID: string | null;
  amount: number;
  date: string;
  category: string | null;
  subcategory: string | null;
  merchantName: string | null;
  source: string | null;
  accountID: string;
  notes: string;
  tags: string[];
}

export interface ITransactionTransferCreateRequest {
  amount: number;
  date: string;
  sourceAccountID: string;
  destinationAccountID: string;
  merchantName: string | null;
  notes: string;
  tags: string[];
}

export interface ITransactionUpdateRequest {
  id: string;
  amount?: number;
  date?: string;
  category?: string | null;
  subcategory?: string | null;
  merchantName?: string | null;
  notes?: string;
  addTags?: string[] | null;
  removeTags?: string[] | null;
}

export interface ITransactionSplitRequest {
  id: string;
  amount: number;
  category: string;
  subcategory: string;
}

export interface ITransactionLinkRequest {
  transactionID: string;
  linkedTransactionID: string;
  dateWindowDays: number;
}

export interface ITransaction {
  id: string;
  syncID: string | null;
  amount: number;
  date: string;
  category: string | null;
  subcategory: string | null;
  merchantName: string | null;
  pending: boolean;
  deleted: Date | null;
  notes: string;
  tags: string[];
  recurringRuleID: string | null;
  accountName: string;
  source: string;
  accountID: string;
  linkedTransactionID: string | null;
  linkedAccountName: string | null;
  linkedDate: string | null;
  linkedAmount: number | null;
  linkedMerchantName: string | null;
  excludedFromTotals?: boolean;
}

export interface IFilters {
  accounts: string[];
  category: string;
  dateRange: [Date | null, Date | null];
  merchantName: string;
  amountRange: [number | null, number | null];
  tags: string[];
}

export class Filters implements IFilters {
  accounts: string[] = [];
  category: string = "";
  dateRange: [Date | null, Date | null] = [null, null];
  merchantName: string = "";
  amountRange: [number | null, number | null] = [null, null];
  tags: string[] = [];

  constructor(filter?: Filters) {
    if (filter) {
      this.accounts = filter.accounts;
      this.category = filter.category;
      this.dateRange = filter.dateRange;
      this.merchantName = filter.merchantName;
      this.amountRange = filter.amountRange;
      this.tags = filter.tags;
    }
  }

  public isEqual(other: Filters): boolean {
    return (
      JSON.stringify([...this.accounts].sort()) ===
        JSON.stringify([...other.accounts].sort()) &&
      this.category === other.category &&
      this.dateRange[0]?.getTime() === other.dateRange[0]?.getTime() &&
      this.dateRange[1]?.getTime() === other.dateRange[1]?.getTime() &&
      this.merchantName === other.merchantName &&
      this.amountRange[0] === other.amountRange[0] &&
      this.amountRange[1] === other.amountRange[1] &&
      JSON.stringify(
        this.tags.map((tag) => tag.trim().toUpperCase()).sort(),
      ) ===
        JSON.stringify(other.tags.map((tag) => tag.trim().toUpperCase()).sort())
    );
  }
}

export enum TransactionCardType {
  Normal,
  Edit,
  Uncategorized,
}

export const hiddenTransactionCategory = "Hide from Budgets";
export const uncategorizedTransactionCategory = "uncategorized";
