import { BodyText, Checkbox } from "@teelur/budget-board-ui";
import React from "react";
import { IUserSettingsUpdateRequest } from "~/models/userSettings";
import { useTranslation } from "react-i18next";
import { useUserSettings } from "~/providers/UserSettingsProvider/UserSettingsProvider";
import { useUpdateUserSettingsMutation } from "~/hooks/mutations/userSettings/useUpdateUserSettingsMutation";
import SettingRow from "~/components/SettingRow/SettingRow";

const EnableAutoCategorizer = (): React.ReactNode => {
  const { t } = useTranslation();
  const { autoCategorizerLastTrained, enableAutoCategorizer } =
    useUserSettings();
  const updateUserSettingsMutation = useUpdateUserSettingsMutation();

  return (
    <SettingRow
      layout="compact"
      title={t("enable_auto_categorizer")}
      description={
        <>
          {t("enable_auto_categorizer_description")}{" "}
          {t("enable_auto_categorizer_warning")}
        </>
      }
      status={
        autoCategorizerLastTrained == null && (
          <BodyText tone="secondary" size="sm" fw={500}>
            {t("enable_auto_categorizer_button_disabled_hover")}
          </BodyText>
        )
      }
    >
      <Checkbox
        aria-label={t("enable_auto_categorizer")}
        checked={enableAutoCategorizer}
        disabled={
          autoCategorizerLastTrained == null ||
          updateUserSettingsMutation.isPending
        }
        onChange={(event) =>
          updateUserSettingsMutation.mutate({
            enableAutoCategorizer: event.currentTarget.checked,
          } as IUserSettingsUpdateRequest)
        }
      />
    </SettingRow>
  );
};

export default EnableAutoCategorizer;
