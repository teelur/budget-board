import { Stack } from "@mantine/core";
import React from "react";
import EnableAutoCategorizer from "./EnableAutoCategorizer/EnableAutoCategorizer";
import AutoCategorizerMinimumProbability from "./AutoCategorizerMinimumProbability/AutoCategorizerMinimumProbability";
import TrainAutoCategorizerModal from "./TrainAutoCategorizerModal/TrainAutoCategorizerModal";
import RunAutoCategorizer from "./RunAutoCategorizer/RunAutoCategorizer";

const AutoCategorizer = (): React.ReactNode => {
  return (
    <Stack gap="0.75rem">
      <EnableAutoCategorizer />
      <AutoCategorizerMinimumProbability />
      <TrainAutoCategorizerModal />
      <RunAutoCategorizer />
    </Stack>
  );
};

export default AutoCategorizer;
