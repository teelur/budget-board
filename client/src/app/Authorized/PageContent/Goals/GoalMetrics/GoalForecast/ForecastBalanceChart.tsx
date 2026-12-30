import { ValueChart } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { SignDisplay } from "~/helpers/currency";
import { useSensitiveAmountFormatter } from "~/hooks/useSensitiveAmountFormatter";
import { IGoalForecastBalanceResponse } from "~/models/goal";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";

interface ForecastBalanceChartProps {
  balances: IGoalForecastBalanceResponse[];
}

const ForecastBalanceChart = (
  props: ForecastBalanceChartProps,
): React.ReactNode => {
  const { t } = useTranslation();
  const { dayjs } = useLocale();
  const formatAmount = useSensitiveAmountFormatter();

  return (
    <ValueChart
      ariaLabel={t("total_balance")}
      height={160}
      data={props.balances.map((point) => ({
        date: dayjs(point.date).format("MMM YYYY"),
        balance: point.balance,
      }))}
      series={[{ key: "balance", label: t("total_balance") }]}
      formatValue={(value) =>
        formatAmount(value, SignDisplay.Auto, undefined, 0)
      }
    />
  );
};

export default ForecastBalanceChart;
