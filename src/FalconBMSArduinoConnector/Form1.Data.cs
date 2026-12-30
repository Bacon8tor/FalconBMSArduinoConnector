using F4SharedMem;
using FalconBMSArduinoConnector.Controls;
using FalconBMSArduinoConnector.Sim;
using FalconBMSArduinoConnector.UI;
using MetroFramework.Forms;
using System.Collections.Generic;
using System.Windows.Forms;

namespace FalconBMSArduinoConnector
{
    /// <summary>
    /// The Data panel: generated from <see cref="FlagCatalog"/> and <see cref="DataFieldCatalog"/>
    /// rather than hand-placed, so every field the serial protocol exposes has a viewer and none
    /// can be silently missed.
    /// </summary>
    public partial class FalconBMSArduinoConnector : MetroForm
    {
        private readonly List<IDataView> _dataViews = new List<IDataView>();

        private void BuildDataPanel()
        {
            var builder = new DataPanelBuilder(this.Theme, DEDFont);
            builder.Build(metroTabControl2);

            _dataViews.Clear();
            _dataViews.AddRange(builder.Views);

            FlagCatalog.AssertShape();

            // A freshly revealed tab should not sit blank for up to one timer tick.
            metroTabControl2.SelectedIndexChanged -= DataTab_SelectedIndexChanged;
            metroTabControl2.SelectedIndexChanged += DataTab_SelectedIndexChanged;
        }

        private void DataTab_SelectedIndexChanged(object sender, System.EventArgs e)
        {
            RefreshVisibleDataView();
        }

        /// <summary>Pushes the current snapshot into the visible tab immediately.</summary>
        private void RefreshVisibleDataView()
        {
            if (!metroDataPanel.Visible) return;

            // Reuses the tick's snapshot rather than sampling the sim again, which also keeps
            // this path backend-agnostic.
            FlightData fd = SnapshotProvider.Current;
            if (fd == null) return;

            UpdateVisibleDataView(fd);
        }

        private void UpdateVisibleDataView(FlightData fd)
        {
            int index = metroTabControl2.SelectedIndex;
            if (index < 0 || index >= _dataViews.Count) return;
            _dataViews[index].Update(fd);
        }

        /// <summary>
        /// Blanks every view, not just the visible one, so switching tabs after BMS exits does
        /// not reveal stale readings.
        /// </summary>
        private void ResetDisplays()
        {
            foreach (var view in _dataViews)
                view.Reset();
        }
    }
}
