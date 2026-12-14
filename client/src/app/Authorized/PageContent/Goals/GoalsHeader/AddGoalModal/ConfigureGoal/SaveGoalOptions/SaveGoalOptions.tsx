import { Stack } from "@mantine/core";
import { UseFieldReturnType } from "@mantine/form";
import React from "react";
import { useTranslation } from "react-i18next";
import { Checkbox, NumberInput, TextInput } from "@teelur/budget-board-ui";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import { useUserSettings } from "~/providers/UserSettingsProvider/UserSettingsProvider";

interface SaveGoalOptionsProps {
  targetAmountField: UseFieldReturnType<number, "input", "controlled">;
  applyAccountAmountField: UseFieldReturnType<boolean, "input", "controlled">;
  trackWithCategoryField: UseFieldReturnType<boolean, "input", "controlled">;
  categoryNameField: UseFieldReturnType<string, "input", "controlled">;
  goalName: string;
}

const SaveGoalOptions = (props: SaveGoalOptionsProps): React.ReactNode => {
  const { t } = useTranslation();
  const { thousandsSeparator, decimalSeparator, currencySymbol } = useLocale();
  const { decimalPlaces } = useUserSettings();

  return (
    <Stack gap={"0.5rem"}>
      <NumberInput
        label={t("target_amount")}
        placeholder={t("enter_target_amount")}
        prefix={currencySymbol}
        min={0}
        decimalScale={decimalPlaces}
        thousandSeparator={thousandsSeparator}
        decimalSeparator={decimalSeparator}
        {...props.targetAmountField.getInputProps()}
      />
      <Checkbox
        label={t("track_goal_with_category")}
        description={t("goal_category_description")}
        checked={props.trackWithCategoryField.getValue()}
        onChange={(event) =>
          props.trackWithCategoryField.setValue(event.currentTarget.checked)
        }
      />
      {props.trackWithCategoryField.getValue() ? (
        // The category is named after the goal unless a different name is entered.
        <TextInput
          label={t("category_name")}
          placeholder={props.goalName}
          {...props.categoryNameField.getInputProps()}
        />
      ) : (
        <Checkbox
          label={t("apply_existing_account_amount_to_goal")}
          checked={props.applyAccountAmountField.getValue()}
          onChange={(event) =>
            props.applyAccountAmountField.setValue(event.currentTarget.checked)
          }
        />
      )}
    </Stack>
  );
};

export default SaveGoalOptions;
