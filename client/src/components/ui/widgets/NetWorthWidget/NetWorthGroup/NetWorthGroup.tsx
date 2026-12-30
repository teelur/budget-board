import { Stack } from "@mantine/core";
import {
  INetWorthWidgetGroup,
  INetWorthWidgetLine,
} from "~/models/widgetSettings";
import NetWorthItem from "./NetWorthItem/NetWorthItem";
import { calculateLineTotal } from "~/helpers/widgets";
import { useAccountTypes } from "~/providers/AccountTypeProvider/AccountTypeProvider";
import { useAssetTypes } from "~/providers/AssetTypeProvider/AssetTypeProvider";
import { IAssetResponse } from "~/models/asset";
import { IAccountResponse } from "~/models/account";

interface NetWorthGroupProps {
  netWorthWidgetGroup: INetWorthWidgetGroup;
  validAccounts: IAccountResponse[];
  validAssets: IAssetResponse[];
  orderedGroups: INetWorthWidgetGroup[];
  isTotal?: boolean;
}

const NetWorthGroup = ({
  netWorthWidgetGroup,
  validAccounts,
  validAssets,
  orderedGroups,
  isTotal,
}: NetWorthGroupProps): React.ReactNode => {
  const { allAccountTypes } = useAccountTypes();
  const { allAssetTypes } = useAssetTypes();

  const sortedLines = netWorthWidgetGroup.lines
    .slice()
    .sort(
      (a: INetWorthWidgetLine, b: INetWorthWidgetLine) => a.index - b.index,
    );

  return (
    <Stack gap={0} justify="center">
      {sortedLines.map((line: INetWorthWidgetLine) => (
        <NetWorthItem
          key={line.id}
          title={line.name}
          isTotal={isTotal}
          totalBalance={calculateLineTotal(
            line,
            validAccounts,
            validAssets,
            orderedGroups.flatMap((g) => g.lines),
            allAccountTypes,
            allAssetTypes,
          )}
        />
      ))}
    </Stack>
  );
};

export default NetWorthGroup;
