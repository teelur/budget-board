import heroLogo from "~/assets/logo/budget-board-hero.svg";
import headerLogo from "~/assets/logo/budget-board-header.svg";
import smallLogo from "~/assets/logo/budget-board-icon-small.svg";

interface BudgetBoardLogoPropsWidth {
  width: number;
  variant?: "header";
}

interface BudgetBoardLogoPropsHeight {
  height: number;
}

const BudgetBoardLogo = (
  props: BudgetBoardLogoPropsHeight | BudgetBoardLogoPropsWidth,
): React.ReactNode => {
  const isHero = "width" in props;

  return (
    <img
      src={
        isHero
          ? props.variant === "header"
            ? headerLogo
            : heroLogo
          : smallLogo
      }
      alt="Budget Board"
      width={isHero ? props.width : props.height}
      height={isHero ? undefined : props.height}
      style={{ display: "block" }}
    />
  );
};

export default BudgetBoardLogo;
