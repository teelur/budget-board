import { Stack } from "@mantine/core";
import React from "react";
import { useTranslation } from "react-i18next";
import AddAccountType from "./AddAccountType/AddAccountType";
import CustomAccountTypeCards from "./CustomAccountTypeCards/CustomAccountTypeCards";
import DisableBuiltInAccountTypes from "./DisableBuiltInAccountTypes/DisableBuiltInAccountTypes";
import { Divider } from "@teelur/budget-board-ui";
import SettingSectionHeading from "~/components/SettingSectionHeading/SettingSectionHeading";

const AccountTypes = (): React.ReactNode => {
  const { t } = useTranslation();

  return (
    <Stack gap="0.75rem">
      <DisableBuiltInAccountTypes />
      <Divider />
      <SettingSectionHeading
        title={t("custom_account_types")}
        description={t("custom_account_types_description")}
        action={<AddAccountType />}
      />
      <CustomAccountTypeCards />
    </Stack>
  );
};

export default AccountTypes;
