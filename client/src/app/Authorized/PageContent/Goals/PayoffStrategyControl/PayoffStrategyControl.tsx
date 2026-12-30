import { SegmentedControl } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import { PayoffStrategy } from "~/models/goal";

interface PayoffStrategyControlProps {
  value: PayoffStrategy | null;
  onChange: (value: PayoffStrategy | null) => void;
  allowNone?: boolean;
  disabled?: boolean;
}

const NONE = "none";

const PayoffStrategyControl = (
  props: PayoffStrategyControlProps,
): React.ReactNode => {
  const { t } = useTranslation();

  return (
    <SegmentedControl
      size="xs"
      color="secondary"
      disabled={props.disabled}
      value={props.value ?? NONE}
      data={[
        ...(props.allowNone ? [{ label: t("no_strategy"), value: NONE }] : []),
        { label: t("snowball"), value: PayoffStrategy.Snowball },
        { label: t("avalanche"), value: PayoffStrategy.Avalanche },
      ]}
      onChange={(value) =>
        props.onChange(value === NONE ? null : (value as PayoffStrategy))
      }
      aria-label={t("payoff_strategy")}
    />
  );
};

export default PayoffStrategyControl;
