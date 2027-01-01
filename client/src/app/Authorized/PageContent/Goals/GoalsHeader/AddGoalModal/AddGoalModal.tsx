import { Stack } from "@mantine/core";
import { BodyText, Button, Modal, Stepper } from "@teelur/budget-board-ui";
import React from "react";
import { PlusIcon } from "lucide-react";
import { useDidUpdate, useDisclosure } from "@mantine/hooks";
import { useTranslation } from "react-i18next";
import SelectType from "./SelectType/SelectType";
import ConfigureGoal, {
  IGoalConfiguration,
} from "./ConfigureGoal/ConfigureGoal";
import SetTarget from "./SetTarget/SetTarget";
import { useLocale } from "~/providers/LocaleProvider/LocaleProvider";
import { GoalType, IGoalCreateRequest, PayoffStrategy } from "~/models/goal";
import { useCreateGoalMutation } from "~/hooks/mutations/goals/useCreateGoalMutation";

const AddGoalModal = (): React.ReactNode => {
  const [selectedGoalType, setSelectedGoalType] = React.useState<string | null>(
    null,
  );
  const [goalConfiguration, setGoalConfiguration] =
    React.useState<IGoalConfiguration>({
      name: "",
      accounts: [],
      targetAmount: 0,
      applyAccountAmount: false,
      trackWithCategory: false,
      categoryName: "",
    });

  const [isOpen, { open, close }] = useDisclosure();
  const [activeStep, setActiveStep] = React.useState(0);

  const { dayjs } = useLocale();
  const { t } = useTranslation();
  const createGoalMutation = useCreateGoalMutation();

  useDidUpdate(() => {
    if (!isOpen) {
      setSelectedGoalType(null);
      setGoalConfiguration({
        name: "",
        accounts: [],
        targetAmount: 0,
        applyAccountAmount: false,
        trackWithCategory: false,
        categoryName: "",
      });
      setActiveStep(0);
    }
  }, [isOpen]);

  const createGoal = (
    completeDate: Date | null,
    monthlyContribution: number,
    payoffStrategy: PayoffStrategy | null,
  ) => {
    const parsedCompleteDate = dayjs(completeDate);
    const newGoal: IGoalCreateRequest = {
      name: goalConfiguration.name,
      completeDate: parsedCompleteDate.isValid()
        ? parsedCompleteDate.format("YYYY-MM-DD")
        : null,
      amount: goalConfiguration.targetAmount,
      applyExistingBalanceTowardsGoal: goalConfiguration.applyAccountAmount,
      monthlyContribution:
        monthlyContribution === 0 ? null : monthlyContribution,
      accountIds: goalConfiguration.accounts,
      payoffStrategy,
      // Only savings goals can be tracked with a category.
      categoryName:
        selectedGoalType === GoalType.SaveGoal &&
        goalConfiguration.trackWithCategory
          ? goalConfiguration.categoryName.trim() ||
            goalConfiguration.name.trim()
          : null,
    };

    createGoalMutation.mutate(newGoal, {
      onSuccess: () => {
        setActiveStep(3);
      },
    });
  };

  return (
    <>
      <Button variant="filled" color="primary" size="compact-sm" onClick={open}>
        <PlusIcon size={22} />
      </Button>
      <Modal opened={isOpen} onClose={close} size="600px" title={t("add_goal")}>
        <Stepper active={activeStep} allowNextStepsSelect={false} w="100%">
          <Stepper.Step label={t("step_1")} description={t("select_type")}>
            <SelectType
              selectedGoalType={selectedGoalType}
              setSelectedGoalType={setSelectedGoalType}
              launchNextDialog={() => setActiveStep(1)}
            />
          </Stepper.Step>
          <Stepper.Step
            label={t("step_2")}
            description={t("configure_details")}
          >
            <ConfigureGoal
              selectedGoalType={selectedGoalType}
              goalConfiguration={goalConfiguration}
              setGoalConfiguration={setGoalConfiguration}
              goBackToPreviousDialog={() => setActiveStep(0)}
              launchNextDialog={() => setActiveStep(2)}
            />
          </Stepper.Step>
          <Stepper.Step label={t("step_3")} description={t("set_target")}>
            <SetTarget
              showPayoffStrategy={
                selectedGoalType === GoalType.PayGoal &&
                goalConfiguration.accounts.length > 1
              }
              goBackToPreviousDialog={() => setActiveStep(1)}
              createGoal={createGoal}
              isCreatingGoal={createGoalMutation.isPending}
            />
          </Stepper.Step>
          <Stepper.Completed>
            <Stack align="center" gap="0.5rem">
              <BodyText tone="primary" size="sm">
                {t("goal_created_successfully")}
              </BodyText>
              {selectedGoalType === GoalType.SaveGoal &&
                goalConfiguration.trackWithCategory && (
                  <BodyText tone="secondary" size="sm" ta="center">
                    {t("goal_category_next_step")}
                  </BodyText>
                )}
              <Button
                variant="filled"
                color="primary"
                size="sm"
                onClick={close}
              >
                {t("close")}
              </Button>
            </Stack>
          </Stepper.Completed>
        </Stepper>
      </Modal>
    </>
  );
};

export default AddGoalModal;
