import assert from "node:assert/strict";
import test from "node:test";
import {
  buildAnnualRecapStats,
  getAnnualRecapCashFlowIntensity,
  isAnnualRecapAvailable,
} from "../src/helpers/annualRecap.ts";
import {
  getAnnualRecapBannerStorageKeys,
  shouldShowAnnualRecapBanner,
} from "../src/helpers/annualRecapBanner.ts";
import {
  buildAnnualRecapBackgroundSvg,
  drawAnnualRecapImageText,
} from "../src/helpers/annualRecapExport.ts";
import { buildAnnualRecapPresentation } from "../src/helpers/annualRecapPresentation.ts";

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
  hideTransactions: false,
  hideAccount: false,
  deleted: null,
});

const transaction = (overrides) => ({
  date: "2026-01-01",
  amount: -1,
  category: "Food",
  subcategory: "Groceries",
  merchantName: "Market",
  accountID: "checking",
  deleted: null,
  linkedTransactionID: null,
  ...overrides,
});

test("scales net cash-flow intensity symmetrically around zero", () => {
  assert.equal(getAnnualRecapCashFlowIntensity(0, 100), 0);
  assert.equal(getAnnualRecapCashFlowIntensity(1, 100), 0.01);
  assert.equal(getAnnualRecapCashFlowIntensity(50, 100), 0.5);
  assert.equal(getAnnualRecapCashFlowIntensity(-50, 100), 0.5);
  assert.equal(getAnnualRecapCashFlowIntensity(-100, 100), 1);
  assert.equal(getAnnualRecapCashFlowIntensity(150, 100), 1);
  assert.equal(getAnnualRecapCashFlowIntensity(10, 0), 0);
});

test("aggregates recap stories while matching budget net cash flow", () => {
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
  assert.equal(stats.netCashFlow, 330);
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
  assert.deepEqual(stats.quietestSpendingMonth, { month: 1, amount: 70 });
  assert.equal(stats.monthlyActivity.length, 12);
  assert.deepEqual(stats.monthlyActivity[0], {
    month: 1,
    income: 0,
    spending: 70,
    netCashFlow: -70,
    transactionCount: 2,
  });
  assert.equal(stats.monthlyActivity[2].netCashFlow, -100);
  assert.equal(stats.positiveCashFlowMonths, 1);
  assert.equal(stats.longestPositiveCashFlowStreak, 1);
  assert.deepEqual(stats.highestNetCashFlowMonth, { month: 2, amount: 500 });
  assert.deepEqual(stats.biggestCashFlowSwing, {
    fromMonth: 2,
    toMonth: 3,
    change: -600,
  });
  assert.deepEqual(stats.largestExpense, {
    merchantName: "Market",
    date: "2026-01-03",
    amount: 45,
  });
  assert.equal(stats.accountValues.assetsChange, 500);
  assert.equal(stats.accountValues.liabilitiesChange, 100);
  assert.equal(stats.accountValues.netWorthChange, 600);
  assert.equal(stats.trackedAssets.valueChange, 200);
  assert.equal(stats.trackedAssets.trackedAssetCount, 1);
  assert.equal(stats.trackedAssets.topAsset.name, "Car");
});

test("matches Budgets account inclusion and excludes hidden transactions", () => {
  const stats = buildAnnualRecapStats({
    year: 2026,
    asOfDate: "2026-01-31",
    categories,
    accountTypes,
    transactions: [
      transaction({
        amount: 1000,
        category: "Salary",
        subcategory: null,
      }),
      transaction({
        accountID: "hidden",
        amount: 2000,
        category: "Salary",
        subcategory: null,
      }),
      transaction({
        accountID: "hidden-transactions",
        amount: 3000,
        category: "Salary",
        subcategory: null,
      }),
      transaction({
        accountID: "deleted-account",
        amount: 4000,
        category: "Salary",
        subcategory: null,
      }),
      transaction({
        amount: 5000,
        category: "Salary",
        subcategory: null,
        deleted: "2026-01-15",
      }),
    ],
    accounts: [
      account("checking", "Checking"),
      { ...account("hidden", "Checking"), hideAccount: true },
      {
        ...account("hidden-transactions", "Checking"),
        hideTransactions: true,
      },
      { ...account("deleted-account", "Checking"), deleted: "2026-01-15" },
    ],
    balances: [],
    assets: [],
    values: [],
  });

  assert.equal(stats.transactionCount, 3);
  assert.equal(stats.income, 7000);
  assert.equal(stats.netCashFlow, 7000);
  assert.equal(stats.monthlyActivity[0].income, 7000);
});

test("sums signed amounts and includes linked transfers in net cash flow", () => {
  const stats = buildAnnualRecapStats({
    year: 2026,
    asOfDate: "2026-01-31",
    categories,
    accountTypes,
    transactions: [
      transaction({ amount: -100 }),
      transaction({ amount: 25 }),
      transaction({
        amount: 50,
        category: "Salary",
        subcategory: null,
      }),
      transaction({
        amount: -20,
        category: "Transfer",
        subcategory: null,
        linkedTransactionID: "linked-transfer",
      }),
    ],
    accounts: [account("checking", "Checking")],
    balances: [],
    assets: [],
    values: [],
  });

  assert.equal(stats.income, 50);
  assert.equal(stats.spending, 125);
  assert.equal(stats.netCashFlow, -45);
  assert.equal(stats.monthlyActivity[0].netCashFlow, -45);
});

test("separates the most-frequent merchant from the highest-spend merchant", () => {
  const stats = buildAnnualRecapStats({
    year: 2026,
    asOfDate: "2026-04-30",
    categories,
    accountTypes,
    transactions: [
      transaction({
        date: "2026-01-10",
        amount: -100,
        merchantName: "Big Box",
      }),
      transaction({
        date: "2026-01-11",
        amount: -10,
        merchantName: "Corner Store",
      }),
      transaction({
        date: "2026-02-11",
        amount: -10,
        merchantName: "Corner Store",
      }),
      transaction({
        date: "2026-03-11",
        amount: 200,
        category: "Salary",
        subcategory: null,
      }),
      transaction({
        date: "2026-04-11",
        amount: -5,
        merchantName: "Market",
      }),
    ],
    accounts: [account("checking", "Checking")],
    balances: [],
    assets: [],
    values: [],
  });

  assert.equal(stats.topMerchant.name, "Big Box");
  assert.deepEqual(stats.mostFrequentMerchant, {
    name: "Corner Store",
    amount: 20,
    transactionCount: 2,
  });
  assert.deepEqual(stats.quietestSpendingMonth, { month: 4, amount: 5 });
  assert.equal(stats.positiveCashFlowMonths, 1);
  assert.deepEqual(stats.highestNetCashFlowMonth, { month: 3, amount: 200 });
  assert.deepEqual(stats.biggestCashFlowSwing, {
    fromMonth: 2,
    toMonth: 3,
    change: 210,
  });
});

test("includes year-over-year and tracked-asset story beats only when applicable", () => {
  const currentStats = buildAnnualRecapStats({
    year: 2026,
    asOfDate: "2026-12-16",
    categories,
    accountTypes,
    transactions: [transaction({ date: "2026-01-10", amount: -20 })],
    accounts: [account("checking", "Checking")],
    balances: [],
    assets: [],
    values: [],
  });
  const previousYearStats = buildAnnualRecapStats({
    year: 2025,
    asOfDate: "2025-12-16",
    categories,
    accountTypes,
    transactions: [transaction({ date: "2025-01-10", amount: -10 })],
    accounts: [account("checking", "Checking")],
    balances: [],
    assets: [],
    values: [],
  });
  const translate = (key) => key;
  const presentationOptions = {
    stats: currentStats,
    t: translate,
    formatAmount: String,
    formatOptionalAmount: (amount) =>
      amount === null ? "Unavailable" : String(amount),
    formatCount: String,
    formatText: (text) => text,
    formatCategory: (category) => category,
    formatDate: (date) => date,
    formatMonth: (month) => `Month ${month}`,
  };
  const comparablePresentation = buildAnnualRecapPresentation({
    ...presentationOptions,
    previousYearStats,
  });
  const comparableTitles = comparablePresentation.slides.map(
    (slide) => slide.title,
  );

  assert.ok(comparableTitles.includes("annual_recap_then_now_title"));
  assert.ok(!comparableTitles.includes("annual_recap_tracked_assets_title"));
  assert.ok(
    comparablePresentation.slides.some((slide) => slide.monthlyActivity),
  );
  const moodboardSlide = comparablePresentation.slides.find(
    (slide) => slide.title === "annual_recap_monthly_moodboard_title",
  );
  assert.equal(moodboardSlide.monthlyActivity[0].netCashFlow, -20);
  assert.equal(moodboardSlide.metrics.length, 0);

  const withTrackedAssetsPresentation = buildAnnualRecapPresentation({
    ...presentationOptions,
    stats: {
      ...currentStats,
      trackedAssets: {
        ...currentStats.trackedAssets,
        trackedAssetCount: 1,
      },
    },
  });
  assert.ok(
    withTrackedAssetsPresentation.slides.some(
      (slide) => slide.title === "annual_recap_tracked_assets_title",
    ),
  );

  const noComparisonPresentation = buildAnnualRecapPresentation({
    ...presentationOptions,
    previousYearStats: {
      ...previousYearStats,
      asOfDate: "2025-11-16",
    },
  });
  assert.ok(
    !noComparisonPresentation.slides.some(
      (slide) => slide.title === "annual_recap_then_now_title",
    ),
  );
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

test("renders image text with BBUI fonts over the themed SVG background", () => {
  const content = {
    year: 2026,
    title: "My <year>",
    subtitle: "Through & including today",
    footer: "Your local recap",
    colors: {
      primary: "#123456",
      secondary: "#789abc",
      textInverse: "#fedcba",
    },
    fonts: {
      body: '"IBM Plex Sans Variable", sans-serif',
      display: '"Plus Jakarta Sans Variable", sans-serif',
    },
    rows: [{ label: "Top merchant", value: `Tom's <Store> & Co.` }],
  };
  const svg = buildAnnualRecapBackgroundSvg(content);
  const textCalls = [];
  const context = {
    fillStyle: "",
    font: "",
    globalAlpha: 1,
    textBaseline: "",
    fillText(text, x, y, maxWidth) {
      textCalls.push({ text, font: this.font, x, y, maxWidth });
    },
  };

  assert.match(svg, /stop-color="#123456"/);
  assert.match(svg, /stop-color="#789abc"/);
  assert.match(svg, /fill="#fedcba"/);
  assert.doesNotMatch(svg, /<text/);
  assert.doesNotMatch(svg, /#152a58|#472779|#d9e7ff/);

  drawAnnualRecapImageText(context, content);
  assert.ok(
    textCalls.some(
      (call) =>
        call.text === "My <year>" &&
        call.font === '700 58px "Plus Jakarta Sans Variable", sans-serif',
    ),
  );
  assert.ok(
    textCalls.some(
      (call) =>
        call.text === "Top merchant" &&
        call.font === '400 21px "IBM Plex Sans Variable", sans-serif',
    ),
  );
  assert.ok(
    textCalls.some(
      (call) =>
        call.text === `Tom's <Store> & Co.` &&
        call.font === '700 31px "Plus Jakarta Sans Variable", sans-serif',
    ),
  );
});

test("keeps short image values natural-sized and fits long values to the row", () => {
  const colors = {
    primary: "#123456",
    secondary: "#789abc",
    textInverse: "#fedcba",
  };
  const shortContent = {
    year: 2026,
    title: "My year",
    subtitle: "Through today",
    footer: "Generated locally",
    colors,
    fonts: {
      body: '"IBM Plex Sans Variable", sans-serif',
      display: '"Plus Jakarta Sans Variable", sans-serif',
    },
    rows: [{ label: "Positive months", value: "4" }],
  };
  const longContent = {
    year: 2026,
    title: "My year",
    subtitle: "Through today",
    footer: "Generated locally",
    colors,
    fonts: {
      body: '"IBM Plex Sans Variable", sans-serif',
      display: '"Plus Jakarta Sans Variable", sans-serif',
    },
    rows: [{ label: "Merchant", value: "A".repeat(120) }],
  };
  const drawCalls = (content) => {
    const calls = [];
    drawAnnualRecapImageText(
      {
        fillStyle: "",
        font: "",
        globalAlpha: 1,
        textBaseline: "",
        fillText(text, x, y, maxWidth) {
          calls.push({ text, font: this.font, x, y, maxWidth });
        },
      },
      content,
    );
    return calls;
  };
  const shortValue = drawCalls(shortContent).find((call) => call.text === "4");
  const longValue = drawCalls(longContent).find(
    (call) => call.text === "A".repeat(120),
  );

  assert.equal(
    shortValue.font,
    '700 31px "Plus Jakarta Sans Variable", sans-serif',
  );
  assert.equal(shortValue.maxWidth, 880);
  assert.equal(
    longValue.font,
    '700 16px "Plus Jakarta Sans Variable", sans-serif',
  );
  assert.equal(longValue.maxWidth, 880);
});
