import { Stack } from "@mantine/core";
import { Divider } from "@teelur/budget-board-ui";
import { LandmarkIcon } from "lucide-react";
import React from "react";
import { useTranslation } from "react-i18next";
import AccountItem from "~/components/AccountItem/AccountItem";
import { IAccountResponse } from "~/models/account";
import GoalMetricCard from "./GoalMetricCard";

interface GoalAccountsProps {
  accounts: IAccountResponse[];
}

const GoalAccounts = (props: GoalAccountsProps): React.ReactNode => {
  const { t } = useTranslation();

  return (
    <GoalMetricCard title={t("accounts")} icon={LandmarkIcon}>
      <Stack gap="0.5rem">
        {props.accounts.map((account, index) => (
          <React.Fragment key={account.id}>
            {index > 0 && <Divider />}
            <AccountItem account={account} />
          </React.Fragment>
        ))}
      </Stack>
    </GoalMetricCard>
  );
};

export default GoalAccounts;
