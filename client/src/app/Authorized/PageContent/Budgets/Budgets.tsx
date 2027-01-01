import { Stack } from "@mantine/core";
import React from "react";
import BudgetsToolbar from "./BudgetsToolbar/BudgetsToolbar";
import { buildTimeToMonthlyTotalsMap } from "~/helpers/transactions";
import BudgetsContent from "./BudgetsContent/BudgetsContent";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import { useBudgetsQuery } from "~/hooks/queries/useBudgetsQuery";
import { useTransactionsQuery } from "~/hooks/queries/useTransactionsQuery";

const Budgets = (): React.ReactNode => {
  const { dayjs } = useLocale();

  const [selectedDates, setSelectedDates] = React.useState<Date[]>([
    dayjs().startOf("month").toDate(),
  ]);

  const budgetsQuery = useBudgetsQuery({
    months: selectedDates,
    enabled: selectedDates.length > 0,
  });

  const transactionsQuery = useTransactionsQuery({
    onlyCountedInTotals: true,
    selectedDates: selectedDates.map((month) => ({
      month: dayjs(month).month() + 1,
      year: dayjs(month).year(),
    })),
  });

  const timeToMonthlyTotalsMap: Map<number, number> = React.useMemo(
    () =>
      buildTimeToMonthlyTotalsMap(selectedDates, transactionsQuery.data ?? []),
    [selectedDates, transactionsQuery.data],
  );

  return (
    <Stack w="100%" maw={1400} gap="0.75rem">
      <BudgetsToolbar
        selectedDates={selectedDates}
        setSelectedDates={setSelectedDates}
        timeToMonthlyTotalsMap={timeToMonthlyTotalsMap}
        showCopy={
          !budgetsQuery.isPending &&
          budgetsQuery.data.length === 0 &&
          selectedDates.length === 1
        }
        isPending={budgetsQuery.isPending}
      />
      <BudgetsContent
        budgets={budgetsQuery.data}
        transactions={transactionsQuery.data ?? []}
        selectedDates={selectedDates}
        selectedDate={
          selectedDates.length === 1 ? (selectedDates[0] ?? null) : null
        }
        isPending={budgetsQuery.isPending}
        isTransactionsPending={transactionsQuery.isPending}
      />
    </Stack>
  );
};

export default Budgets;
