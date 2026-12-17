import { SimpleGrid } from "@mantine/core";
import { MetricTile, SpotlightCard } from "@teelur/budget-board-ui";
import React from "react";
import type { AnnualRecapStoryMetric } from "~/helpers/annualRecapPresentation";

interface AnnualRecapStoryCardProps {
  title: string;
  description: string;
  metrics: AnnualRecapStoryMetric[];
}

const AnnualRecapStoryCard = ({
  title,
  description,
  metrics,
}: AnnualRecapStoryCardProps): React.ReactNode => (
  <SpotlightCard title={title} description={description}>
    <SimpleGrid cols={{ base: 1, sm: 2 }} spacing="md">
      {metrics.map((metric) => (
        <MetricTile
          key={metric.label}
          label={metric.label}
          value={metric.value}
          detail={metric.detail}
          variant="inverse"
        />
      ))}
    </SimpleGrid>
  </SpotlightCard>
);

export default AnnualRecapStoryCard;
