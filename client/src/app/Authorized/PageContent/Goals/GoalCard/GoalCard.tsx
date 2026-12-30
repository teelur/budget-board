import React from "react";
import { IGoalResponse } from "~/models/goal";
import { useDisclosure } from "@mantine/hooks";
import EditableGoalCardContent from "./EditableGoalCardContent/EditableGoalCardContent";
import GoalCardContent from "./GoalCardContent/GoalCardContent";
import { Card } from "@teelur/budget-board-ui";

interface GoalCardProps {
  goal: IGoalResponse;
  includeInterest: boolean;
  /** Makes the card a link to the goal; without it the goal can be edited. */
  onOpen?: () => void;
}

const GoalCard = (props: GoalCardProps): React.ReactNode => {
  const [isEditing, { toggle: toggleEdit }] = useDisclosure();

  return (
    <Card
      w="100%"
      hoverable={!isEditing && !!props.onOpen}
      onClick={(e: React.MouseEvent) => {
        e.stopPropagation();
        if (!isEditing) {
          props.onOpen?.();
        }
      }}
    >
      {isEditing ? (
        <EditableGoalCardContent
          goal={props.goal}
          includeInterest={props.includeInterest}
          toggleIsSelected={toggleEdit}
        />
      ) : (
        <GoalCardContent
          goal={props.goal}
          includeInterest={props.includeInterest}
          toggleIsSelected={props.onOpen ? undefined : toggleEdit}
        />
      )}
    </Card>
  );
};

export default GoalCard;
