import { LoadingOverlay, NumberInput } from "@teelur/budget-board-ui";
import React from "react";
import { IUserSettingsUpdateRequest } from "~/models/userSettings";
import { useTranslation } from "react-i18next";
import { useField } from "@mantine/form";
import { useUserSettings } from "~/providers/UserSettingsProvider/UserSettingsProvider";
import { useUpdateUserSettingsMutation } from "~/hooks/mutations/userSettings/useUpdateUserSettingsMutation";
import SettingRow from "~/components/SettingRow/SettingRow";

const AutoCategorizerMinimumProbability = (): React.ReactNode => {
  const { t } = useTranslation();
  const { autoCategorizerMinimumProbabilityPercentage } = useUserSettings();
  const updateUserSettingsMutation = useUpdateUserSettingsMutation();

  const minimumProbabilityField = useField<number>({
    initialValue: 0,
  });

  React.useEffect(() => {
    minimumProbabilityField.setValue(
      autoCategorizerMinimumProbabilityPercentage,
    );
  }, [autoCategorizerMinimumProbabilityPercentage]);

  return (
    <SettingRow
      title={t("auto_categorizer_minimum_probability")}
      description={t("auto_categorizer_minimum_probability_description")}
    >
      <LoadingOverlay visible={updateUserSettingsMutation.isPending} />
      <NumberInput
        aria-label={t("auto_categorizer_minimum_probability")}
        {...minimumProbabilityField.getInputProps()}
        onBlur={() =>
          updateUserSettingsMutation.mutate({
            autoCategorizerMinimumProbabilityPercentage:
              minimumProbabilityField.getValue(),
          } as IUserSettingsUpdateRequest)
        }
        decimalScale={0}
        min={0}
        max={100}
        suffix="%"
      />
    </SettingRow>
  );
};

export default AutoCategorizerMinimumProbability;
