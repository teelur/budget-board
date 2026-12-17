import assert from "node:assert/strict";
import test from "node:test";
import {
  buildAnnualRecapStats,
  isAnnualRecapAvailable,
} from "../src/helpers/annualRecap.ts";
import {
  getAnnualRecapBannerStorageKeys,
  shouldShowAnnualRecapBanner,
} from "../src/helpers/annualRecapBanner.ts";
import { buildAnnualRecapSvg } from "../src/helpers/annualRecapExport.ts";

const categories = [
  { value: "Food", categoryType: "expense", parent: "" },
  { value: "Groceries", categoryType: "expense", parent: "Food" },
  { value: "Salary", categoryType: "income", parent: "" },
  { value: "Transfer", categoryType: "expense", parent: "" },
  {
    value: "Transfer to savings",
    categoryType: "expense",
    parent: "Transfer",
  },
];

const accountTypes = [
  { value: "Checking", classification: "asset" },
  { value: "Credit", classification: "liability" },
];

const account = (id, type) => ({
  id,
  type,
  hideAccount: false,
  deleted: null,
});

const transaction = (overrides) => ({
  date: "2026-01-01",
  amount: -1,
  category: "Food",
  subcategory: "Groceries",
  merchantName: "Market",
  deleted: null,
  linkedTransactionID: null,
  ...overrides,
});

test("aggregates the year-to-date recap and excludes transfers and deleted activity", () => {
  const stats = buildAnnualRecapStats({
    year: 2026,
    asOfDate: "2026-12-16",
    categories,
    accountTypes,
    transactions: [
      transaction({ date: "2026-01-03", amount: -45 }),
      transaction({
        date: "2026-01-04",
        amount: -25,
        merchantName: "market",
      }),
      transaction({
        date: "2026-02-01",
        amount: 500,
        category: "Salary",
        subcategory: null,
      }),
      transaction({
        date: "2026-03-01",
        amount: -100,
        category: "Transfer",
        linkedTransactionID: "linked-transfer",
      }),
      transaction({ date: "2026-03-02", amount: -20, deleted: "deleted" }),
      transaction({ date: "2026-12-20", amount: -30 }),
    ],
    accounts: [account("checking", "Checking"), account("credit", "Credit")],
    balances: [
      { accountID: "checking", amount: 1000, date: "2025-12-31" },
      { accountID: "checking", amount: 1500, date: "2026-12-15" },
      { accountID: "credit", amount: -200, date: "2025-12-31" },
      { accountID: "credit", amount: -100, date: "2026-12-14" },
    ],
    assets: [
      {
        id: "car",
        name: "Car",
        currentValue: 5000,
        valueDate: "2026-12-15",
        hide: false,
        deleted: false,
      },
      {
        id: "hidden",
        name: "Hidden asset",
        currentValue: 100000,
        valueDate: "2026-12-15",
        hide: true,
        deleted: false,
      },
    ],
    values: [
      { assetID: "car", amount: 4800, date: "2025-12-31" },
      { assetID: "car", amount: 5000, date: "2026-12-15" },
    ],
  });

  assert.equal(stats.transactionCount, 3);
  assert.equal(stats.spending, 70);
  assert.equal(stats.income, 500);
  assert.equal(stats.netCashFlow, 430);
  assert.deepEqual(stats.topSpendingCategory, {
    value: "Groceries",
    amount: 70,
    transactionCount: 2,
  });
  assert.deepEqual(stats.topMerchant, {
    name: "Market",
    amount: 70,
    transactionCount: 2,
  });
  assert.deepEqual(stats.highestSpendingMonth, { month: 1, amount: 70 });
  assert.deepEqual(stats.largestExpense, {
    merchantName: "Market",
    date: "2026-01-03",
    amount: 45,
  });
  assert.equal(stats.accountValues.assetsChange, 500);
  assert.equal(stats.accountValues.liabilitiesChange, 100);
  assert.equal(stats.accountValues.netWorthChange, 600);
  assert.equal(stats.trackedAssets.valueChange, 200);
  assert.equal(stats.trackedAssets.topAsset.name, "Car");
});

test("does not infer a zero opening balance when historical coverage is missing", () => {
  const stats = buildAnnualRecapStats({
    year: 2026,
    asOfDate: "2026-12-16",
    categories,
    accountTypes,
    transactions: [],
    accounts: [account("checking", "Checking")],
    balances: [{ accountID: "checking", amount: 700, date: "2026-02-01" }],
    assets: [
      {
        id: "car",
        name: "Car",
        currentValue: 5000,
        valueDate: "2026-12-15",
        hide: false,
        deleted: false,
      },
    ],
    values: [{ assetID: "car", amount: 5000, date: "2026-12-15" }],
  });

  assert.equal(stats.accountValues.assetsAtEnd, 700);
  assert.equal(stats.accountValues.assetsChange, null);
  assert.equal(stats.accountValues.netWorthChange, null);
  assert.equal(stats.trackedAssets.valueAtStart, null);
  assert.equal(stats.trackedAssets.valueChange, null);
});

test("makes the recap available only in December", () => {
  assert.equal(isAnnualRecapAvailable(new Date(2026, 11, 16)), true);
  assert.equal(isAnnualRecapAvailable(new Date(2026, 0, 1)), false);
});

test("shows the announcement only in December and respects its dismissal choices", () => {
  const december = new Date(2026, 11, 16);
  const january = new Date(2027, 0, 1);

  assert.equal(shouldShowAnnualRecapBanner(december, false, false), true);
  assert.equal(shouldShowAnnualRecapBanner(december, true, false), false);
  assert.equal(shouldShowAnnualRecapBanner(december, false, true), false);
  assert.equal(shouldShowAnnualRecapBanner(january, false, false), false);
  assert.notEqual(
    getAnnualRecapBannerStorageKeys(2026).dismissedForSession,
    getAnnualRecapBannerStorageKeys(2027).dismissedForSession,
  );
  assert.notEqual(
    getAnnualRecapBannerStorageKeys(2026).dismissedPermanently,
    getAnnualRecapBannerStorageKeys(2027).dismissedPermanently,
  );
});

test("escapes all exported labels and values before creating the SVG image", () => {
  const svg = buildAnnualRecapSvg({
    year: 2026,
    title: "My <year>",
    subtitle: "Through & including today",
    footer: "Your local recap",
    colors: {
      primary: "#123456",
      secondary: "#789abc",
      textInverse: "#fedcba",
    },
    rows: [{ label: "Top merchant", value: `Tom's <Store> & Co.` }],
  });

  assert.match(svg, /My &lt;year&gt;/);
  assert.match(svg, /Through &amp; including today/);
  assert.match(svg, /Tom&apos;s &lt;Store&gt; &amp; Co\./);
  assert.match(svg, /stop-color="#123456"/);
  assert.match(svg, /stop-color="#789abc"/);
  assert.match(svg, /fill="#fedcba"/);
  assert.doesNotMatch(svg, /<Store>/);
  assert.doesNotMatch(svg, /#152a58|#472779|#d9e7ff/);
});
