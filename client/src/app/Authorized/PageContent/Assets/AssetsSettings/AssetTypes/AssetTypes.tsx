import { Stack } from "@mantine/core";
import { Divider } from "@teelur/budget-board-ui";
import React from "react";
import { useTranslation } from "react-i18next";
import AddAssetType from "./AddAssetType/AddAssetType";
import DisableBuiltInAssetTypes from "./DisableBuiltInAssetTypes/DisableBuiltInAssetTypes";
import CustomAssetTypeCards from "./CustomAssetTypeCards/CustomAssetTypeCards";
import SettingSectionHeading from "~/components/SettingSectionHeading/SettingSectionHeading";

const AssetTypes = (): React.ReactNode => {
  const { t } = useTranslation();

  return (
    <Stack gap="0.75rem">
      <DisableBuiltInAssetTypes />
      <Divider />
      <SettingSectionHeading
        title={t("custom_asset_types")}
        description={t("custom_asset_types_description")}
        action={<AddAssetType />}
      />
      <CustomAssetTypeCards />
    </Stack>
  );
};

export default AssetTypes;
